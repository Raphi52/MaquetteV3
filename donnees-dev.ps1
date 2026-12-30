# Branche RIG V3 sur les DONNEES DE DEVELOPPEMENT : une copie de RIG_DEV TELLE QUELLE,
# au lieu des donnees de demonstration (Metier/JeuDemo.cs).
#
#   .\donnees-dev.ps1            prepare les bases (la 1re fois : ~24 min), demarre le
#                                serveur V3, pose RIGV3_SERVEUR / RIGV3_COMPTE / RIGV3_GREFFES
#   .\donnees-dev.ps1 -Lancer    ... puis lance l'application (bin\Debug) branchee
#   .\donnees-dev.ps1 -Completer cherche de nouveau TOUT ce que l'elargissement demande, et ajoute ce qui manque
#   .\donnees-dev.ps1 -Refaire   refait la copie en entier : les preferences des agents y sont perdues
#   .\donnees-dev.ps1 -Partager  ... et ouvre ces donnees aux collegues, sur le reseau d'Amitel (port 5081)
#   .\donnees-dev.ps1 -Arreter   arrete le serveur lance par ce script, et le partage
#   .\dev.ps1, .\lancer.ps1      l'appellent d'office (mode par defaut depuis le 2026-11-24 ;
#                                -Demo pour la demonstration)
#
# Ce qui est prepare (Outils\Repetition\DonneesDev.cs, commande "donnees-dev") :
#   - RIG_DEV est LU sur SQL-DEV\DEV (SELECT seul) ; la copie s'ecrit TELLE QUELLE
#     sur le SQL Server Docker de ce poste (vrais noms, vrais documents) ;
#   - elle garde 200 lignes par table et leurs parents, ELARGIE aux tables de reference entieres,
#     aux lignes enfants des liens metier (parties d'une instance, lignes d'une facture...),
#     aux cas des gestes du parcours et aux dossiers entiers des demandes qui attendent
#     (DonneesDev.cs, Elargissement) ;
#   - elle est transferee dans une base V3 (comptes, droits, reglages, compteurs) ;
#   - une base commune porte le greffe 3801 au catalogue ;
#   - l'agent est un administrateur d'Amitel de la copie (ta session Windows n'en est pas
#     forcement un dans RIG_DEV, d'ou RIGV3_COMPTE et un serveur en
#     Development, seul a ecouter ce changement de compte).
# Les noms des bases et de l'agent : %LOCALAPPDATA%\RigV3\donnees-dev.json. RIGV3_DONNEES_DEV = un autre fichier (et RIGV3_SQL
# son serveur) : un jeu prepare sur un SQL Server a soi, sans toucher celui de l'utilisateur (repetition du jour J, lot 7 du
# plan-72560f4a : docs\reconstruction\couverture-v2\repetition-jour-j.md).
#
# L'elargissement a change depuis (un cas, un lien, une grappe de plus dans DonneesDev.cs) : les lignes qu'il
# demande en plus sont AJOUTEES aux deux bases en place, des l'appel suivant, sans rien refaire
# (Outils\Repetition\CompleterCopie.cs, 2026-12-17) : aucune ligne existante modifiee ni supprimee, les preferences
# des agents restent, un second passage n'ajoute rien, le serveur n'est pas arrete. Une sauvegarde des deux bases
# est prise avant (BACKUP DATABASE, dossier de sauvegarde du conteneur). Une ligne de RIG_DEV nee apres la copie
# n'entre pas ; une ligne dont l'application a deja pris l'identifiant entre dans la copie, pas dans la base V3
# (comptee a l'ecran, notee dans rec.Rejet). Compter 5 minutes si tout est a chercher, une seule fois.
# RIG_DEV injoignable : c'est dit, et le jeu en place sert tel quel.
#
# Les tables du modele neuf se remplissent de la copie au meme appel (Serveur\Import, 2026-12-23) : les tables nouvelles, et les lignes que
# l'elargissement vient d'ajouter aux tables deja importees ; ce que les agents ont cree, corrige ou supprime reste. IMPORT REFUSE (un ecart, un
# rejet, la copie hors ligne alors que des tables n'ont jamais ete remplies) : ce script s'arrete en erreur, la raison en rouge, AVANT de toucher au
# serveur -- celui qui tourne reste en service. Le 2026-12-22, le serveur neuf etait lance quand meme, sur des tables vides : plus un dossier.
#
# Une migration nouvelle (Base\migrations) est jouee sur la base V3 et la base commune en place, des l'appel suivant,
# sans rien refaire (DonneesDev.cs, MettreAJourAsync, 2026-12-17). Ces bases servent a toutes les copies de travail du
# poste : une migration jouee ne se modifie plus, la finir avant d'appeler ce script ou verifier-copie.ps1.
# SAUF une migration qui RETIRE ou RENOMME (DROP TABLE, DROP COLUMN, sp_rename...) : appele depuis une copie de travail,
# ce script lui donne un jeu a part (Outils\Repetition\JeuDeCopie.cs, 2026-12-22 ; moins de 2 minutes, une fois), decrit
# dans donnees-dev-<copie>.json. Le jeu partage ne la recoit que du dossier principal, une fois son code dans main : le
# meme appel relance alors le serveur partage sur ce code. Avant cela, la copie la jouait sur la base de tous, et les
# ecrans des autres repondaient 500.
#
# Le serveur tourne depuis sa PROPRE sortie (%LOCALAPPDATA%\RigV3\serveur-dev-<date>) : il ne
# verrouille ni Serveur\bin ni bin\Debug, que les bancs et l'app recompilent. Il reste
# lance apres ce script, et apres la session qui l'a appele : lance par WMI, il n'est pas dans
# son Job (une session d'agent Autowin en est un, qui tue ses processus a sa fermeture).
# -Arreter l'arrete, lui seul (reconnu a sa ligne de commande : Get-ServeurDev).
# Un second appel le reprend tel quel si son code est a jour, et le RELANCE s'il a ete construit
# sur un code serveur plus ancien que celui du depot (2026-11-25 : sinon les ecrans branches par
# les autres fils restaient sur leurs exemples) : le commit apres "+" dans la version de /sante
# est compare (git diff) a Serveur\, aux projets qu'il reference de proche en proche et aux
# fichiers MSBuild de la racine ; un changement de web\ (React) ou de l'ecran seul ne le relance
# pas. La relance construit d'abord dans un dossier NEUF (la dll du serveur en cours est
# verrouillee), puis arrete l'ancien et demarre le neuf : quelques secondes de coupure.
# Jamais arrete : un serveur lance hors de ce script (message). Repris tel quel, avec un
# avertissement : une version sans commit, un commit inconnu du depot, git absent.
#
# -Partager (2026-12-29, conv-3289) : la maquette de ged2, ouverte par un collegue, ne montrait que ses exemples, le serveur
# n'ecoutant que ce poste. Un SECOND serveur, meme code et memes bases, ecoute l'adresse de ce poste sur le reseau du domaine
# (elle seule : ni Tailscale, ni WSL). Il tourne en Production : chacun est reconnu par sa session Windows et l'en-tete
# RIGV3_COMPTE est ignore ; en Development, n'importe qui s'y dirait administrateur. Une fois ouvert, les appels suivants de ce
# script le gardent sur le code du 5080. Apres un redemarrage du poste : relancer -Partager.
# Cote collegue : \\ged2\rig\Projets IA\RIG\Ouvrir RigV3Desktop avec les donnees.cmd.
#
# Jarvitel (2026-12-30, conv-3320) : le dossier principal, sur le port 5080, lance aussi le relais qui porte a l'Autowin de ce poste
# les messages de la barre, les siens ET ceux des collegues du partage (decision de Raphael Vilain). Sans lui, la barre
# repondait « Jarvitel n'est pas joignable » pour toujours. La cle est tiree une fois, dans %LOCALAPPDATA%\RigV3\jarvitel-relais\
# reglages.json, jamais dans le depot. Une machine ou RIGV3_JARVITEL_CLE est posee pour l'utilisateur sert un autre serveur : laissee.
#
# Les variables sont posees dans CE processus PowerShell : appele par "&" ou depuis
# dev.ps1, l'application lancee ensuite les herite. Docs : docs\reconstruction\architecture.md,
# "Travailler sur les donnees de developpement".

param(
    [switch]$Lancer,
    [switch]$Refaire,
    [switch]$Completer,
    [switch]$Arreter,
    [switch]$Partager,
    [int]$Port = 5080
)

$ErrorActionPreference = 'Stop'
$racine = $PSScriptRoot
$reglages = Join-Path $env:LOCALAPPDATA 'RigV3'
$fichierDonnees = if ($env:RIGV3_DONNEES_DEV) { $env:RIGV3_DONNEES_DEV } else { Join-Path $reglages 'donnees-dev.json' }
$adresse = "http://127.0.0.1:$Port"

# Ce dossier est-il une copie de travail (git worktree) ? Alors le nom de son jeu a part ; le dossier principal n'en a pas.
function Get-FichierCopie([string]$Dossier, [string]$Reglages) {
    $ErrorActionPreference = 'Continue'   # hors d'un depot, git ecrit sur stderr : son code decide
    $git = & git -C $Dossier rev-parse --path-format=absolute --git-dir --git-common-dir 2>$null
    if ($LASTEXITCODE -ne 0 -or $git[0] -eq $git[1]) { return $null }
    return Join-Path $Reglages "donnees-dev-$(Split-Path $Dossier -Leaf).json"
}
# Le compte sa du SQL Server Docker (docker-compose.yml, Base\BaseJetable.cs) : RIGV3_SQL_MDP s'il est change.
$mdp = if ($env:RIGV3_SQL_MDP) { $env:RIGV3_SQL_MDP } else { 'RigV3_dev_2026!' }

function Ecrire($texte, $couleur = 'Gray') { Write-Host $texte -ForegroundColor $couleur }

# Le serveur que CE script a lance sur ce port, s'il vit encore : le dotnet qui charge une dll de
# %LOCALAPPDATA%\RigV3\serveur-dev* sur cette adresse, ce que Start-ServeurDev est seul a lancer. Jamais un autre
# processus. Reconnu a sa ligne de commande, pas a une note sur disque : la note perdue, notre serveur passait pour
# celui d'un autre ; perime, il n'etait plus jamais relance, et l'ecran appelait une adresse qu'il n'avait pas (404).
function Get-ServeurDev([string]$Motif = [regex]::Escape($adresse)) {
    $lancement = [regex]::Escape((Join-Path $reglages 'serveur-dev')) + '[^\\"]*\\RigV3\.Serveur\.dll"?\s+--urls\s+' + $Motif + '\s*$'
    $p = Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -match $lancement } | Select-Object -First 1
    if ($p) { return Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue }
    return $null
}

# Le serveur partage, quelle que soit l'adresse que le reseau avait donnee au poste a son lancement.
$portPartage = 5081
$motifPartage = "http://(?!127\.)[\d.]+:$portPartage"
function Stop-Partage {
    $s = Get-ServeurDev $motifPartage
    if ($s) { $s.Kill(); $null = $s.WaitForExit(10000); Ecrire "Partage des donnees arrete (pid $($s.Id))." }
}

# --- Jarvitel : les reglages du relais { serveur, jumeaux, cle }, lus aussi par Outils\Jarvitel\rig.mjs ---
$reglagesRelais = Join-Path $reglages 'jarvitel-relais\reglages.json'
$lanceurRelais = Join-Path $racine 'Outils\Jarvitel\lancer-relais.ps1'
function Get-ReglagesRelais { if (Test-Path $reglagesRelais) { Get-Content $reglagesRelais -Raw | ConvertFrom-Json } }
function Set-ReglagesRelais([string]$Cle, [string[]]$Jumeaux) {
    New-Item -ItemType Directory -Force (Split-Path $reglagesRelais) | Out-Null
    [IO.File]::WriteAllText($reglagesRelais, (@{ serveur = $adresse; jumeaux = @($Jumeaux | Where-Object { $_ }); cle = $Cle } | ConvertTo-Json))
}

# Ce serveur admet-il cette cle ? Un fil illisible : 400 une fois la cle admise, 503 sans cle au serveur, 401 pour une autre. Rien n'est fait.
function Test-CleRelais([string]$Racine, [string]$Cle) {
    try { $null = Invoke-WebRequest -UseBasicParsing -Uri "$Racine/jarvitel/mains/x/outils" -Headers @{ 'X-RigV3-Jarvitel-Cle' = $Cle } -TimeoutSec 5; return $true }
    catch { return $_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 400 }
}

function Stop-ServeurDev {
    $s = Get-ServeurDev
    if ($s) { $s.Kill(); $null = $s.WaitForExit(10000); Ecrire "Serveur de developpement arrete (pid $($s.Id))." }
}

# La sante du serveur sur cette adresse : $null si rien ne repond.
function Get-Sante([string]$Racine = $adresse) {
    try { return Invoke-RestMethod -Uri "$Racine/sante" -TimeoutSec 3 }
    catch {
        $r = $_.Exception.Response
        if ($r) {   # 503 : le serveur repond, sa base non -- le corps le dit
            try { return (New-Object IO.StreamReader($r.GetResponseStream())).ReadToEnd() | ConvertFrom-Json } catch { return [pscustomobject]@{ etat = 'illisible' } }
        }
        return $null
    }
}

# Les sources du serveur, en chemins du depot pour git : Serveur\ et les projets qu'il reference, de proche en proche
# (ProjectReference), plus les fichiers que MSBuild et dotnet lisent pour tous les projets depuis la racine. Ce qui
# n'y est pas (web\, Pont\, l'ecran) ne change pas le serveur.
function Get-SourcesServeur([string]$depot) {
    $ErrorActionPreference = 'Stop'   # un projet illisible leve : Test-CodeServeur le dit
    $depot = [IO.Path]::GetFullPath($depot).TrimEnd('\')
    $dossiers = New-Object System.Collections.Generic.List[string]
    $aLire = New-Object System.Collections.Generic.Queue[string]
    $aLire.Enqueue((Join-Path $depot 'Serveur\RigV3.Serveur.csproj'))
    while ($aLire.Count -gt 0) {
        $projet = [IO.Path]::GetFullPath($aLire.Dequeue())
        $dossier = Split-Path $projet -Parent
        if ($dossiers -contains $dossier) { continue }
        $dossiers.Add($dossier)
        foreach ($ref in ([xml](Get-Content $projet -Raw)).SelectNodes("//*[local-name()='ProjectReference']")) {
            $aLire.Enqueue((Join-Path $dossier $ref.GetAttribute('Include')))
        }
    }
    foreach ($dossier in $dossiers) {   # un projet hors du depot n'a pas d'historique a comparer
        if ($dossier.StartsWith("$depot\", [StringComparison]::OrdinalIgnoreCase)) { $dossier.Substring($depot.Length + 1).Replace('\', '/') }
    }
    'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props', 'global.json', 'NuGet.config'
}

# Le code du serveur en cours face au depot : 'a-jour', 'perime', ou 'illisible' (version sans commit apres "+",
# git absent, commit inconnu du depot, projets illisibles) -- le serveur est alors repris tel quel, avec un avertissement.
# Le commit est celui que le SDK .NET inscrit dans la version a la compilation (SourceRevisionId : la tete du depot).
function Test-CodeServeur([string]$version, [string]$depot) {
    $ErrorActionPreference = 'Continue'   # git ecrit sur stderr (commit inconnu) : son code de sortie decide, sans lever
    $r = [pscustomobject]@{ etat = 'illisible'; commit = $null; tete = $null; raison = $null }
    if ($version -notmatch '\+([0-9a-fA-F]{7,40})\b') { $r.raison = "version '$version' sans commit apres '+'"; return $r }
    $r.commit = $Matches[1]
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { $r.raison = 'git introuvable'; return $r }
    $tete = & git -C $depot rev-parse HEAD 2>$null
    if ($LASTEXITCODE -ne 0) { $r.raison = "$depot n'est pas un depot git"; return $r }
    $r.tete = "$tete".Trim()
    try { $sources = @(Get-SourcesServeur $depot) }
    catch { $r.raison = "projets du serveur illisibles ($($_.Exception.Message))"; return $r }
    & git -C $depot diff --quiet $r.commit $r.tete -- @sources 2>$null
    switch ($LASTEXITCODE) {
        0 { $r.etat = 'a-jour' }
        1 { $r.etat = 'perime' }
        default { $r.raison = "commit $($r.commit) inconnu du depot $depot" }
    }
    return $r
}

if ($Arreter) { if ($Port -eq 5080) { & $lanceurRelais -Arreter; Stop-Partage }; Stop-ServeurDev; return }

# --- 1. Le SQL Server Docker de ce poste ------------------------------------------------
# Il REPOND : Docker n'est pas interroge (le healthcheck du conteneur fait cette meme connexion, docker-compose.yml).
# Docker Desktop peut se figer, conteneurs toujours en service : "docker ps" ne rendait alors jamais la main, et dev.ps1
# restait muet, sans fenetre (2026-12-20, conv-3000 : moteur fige depuis le matin, SQL du port 14330 en service). Il ne
# repond pas : Docker est interroge, chaque appel borne -- un moteur fige est dit, pas attendu. Banc LanceursCheck.
# La connexion : RIGV3_SQL (le serveur des bancs, Base\BaseJetable.cs), sinon le conteneur de docker-compose.yml.
$chaineSql = if ($env:RIGV3_SQL) { $env:RIGV3_SQL } else {
    "Server=127.0.0.1,$(if ($env:RIGV3_SQL_PORT) { $env:RIGV3_SQL_PORT } else { 14330 });User ID=sa;Password=$mdp;TrustServerCertificate=True" }

# Vrai si le SQL Server de developpement accepte une connexion, en 5 s au plus.
function Test-SqlDev {
    try {
        $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $chaineSql
        $b['Connect Timeout'] = 5   # pas $b.ConnectTimeout : PowerShell le lit comme une cle du dictionnaire, refusee
        $c = New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
        try { $c.Open(); return $true } finally { $c.Dispose() }
    }
    # Serveur absent, arrete ou qui refuse : Start-SqlDev demande alors a Docker. Les SEULES erreurs de connexion : toute
    # autre (chaine RIGV3_SQL mal formee, ligne fautive ici) leve. Le 2026-12-20, un catch large changeait l'erreur d'un
    # $b.ConnectTimeout refuse en "SQL absent" a chaque appel, SQL en service compris.
    catch [System.Data.SqlClient.SqlException] { return $false }
}

# docker $Arguments, attendu $Secondes au plus : son code et sa sortie. Un docker qui ne rend pas la main est arrete
# (lui et ses enfants) et rend le code -1.
function Invoke-Docker([string[]]$Arguments, [int]$Secondes = 20) {
    $ErrorActionPreference = 'Continue'   # en 'Stop', la 1re ligne d'erreur de taskkill leverait
    $programme = Get-Command docker -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $programme) { return [pscustomobject]@{ code = 1; sortie = 'docker introuvable' } }
    $d = New-Object Diagnostics.ProcessStartInfo $programme.Source, (($Arguments | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' ')
    $d.UseShellExecute = $false; $d.CreateNoWindow = $true; $d.RedirectStandardOutput = $true; $d.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($d)
    $sortie = $p.StandardOutput.ReadToEndAsync(); $erreur = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($Secondes * 1000)) {
        & taskkill /PID $p.Id /T /F 2>&1 | Out-Null
        return [pscustomobject]@{ code = -1; sortie = "sans reponse en $Secondes s" }
    }
    $p.WaitForExit()   # la fin des deux lectures
    return [pscustomobject]@{ code = $p.ExitCode; sortie = "$($sortie.Result) $($erreur.Result)".Trim() }
}

function Start-SqlDev {
    if (Test-SqlDev) { return }
    $etat = Invoke-Docker @('ps', '--filter', 'name=^rigv3-sql$', '--format', '{{.Status}}')
    if ($etat.code -eq -1) {
        throw "Docker ne repond plus (docker ps $($etat.sortie)) et le SQL Server de developpement non plus : redemarrer Docker Desktop (icone de la barre des taches, Restart), puis relancer."
    }
    if ($etat.code -ne 0) { throw "Docker ne repond pas ($($etat.sortie)) : demarrer Docker Desktop, puis relancer." }
    if (-not $etat.sortie) {
        Ecrire 'SQL Server de developpement arrete : docker compose up -d'
        & docker compose -f (Join-Path $racine 'docker-compose.yml') up -d
        if ($LASTEXITCODE -ne 0) { throw 'docker compose up -d a echoue.' }
    }
    $limite = (Get-Date).AddMinutes(2)
    while (-not (Test-SqlDev)) {
        if ((Get-Date) -gt $limite) { throw "Le SQL Server de developpement ne repond toujours pas 2 min apres son demarrage : voir docker logs rigv3-sql." }
        Start-Sleep -Seconds 2
    }
}
Start-SqlDev

# --- 2. Les bases (deja pretes : quelques secondes) -------------------------------------
Ecrire 'Donnees de developpement : verification des bases (la premiere preparation prend ~24 min)...'
$options = @('run', '--project', (Join-Path $racine 'Outils\Repetition\RigV3.Repetition.csproj'), '--', 'donnees-dev', '--fichier', $fichierDonnees)
if ($Refaire) { $options += '--refaire' }
if ($Completer) { $options += '--completer' }
# RIGV3_DONNEES_DEV : le jeu est deja a part, il n'y a personne a proteger.
$fichierCopie = if ($env:RIGV3_DONNEES_DEV) { $null } else { Get-FichierCopie $racine $reglages }
if ($fichierCopie) { $options += @('--fichier-copie', $fichierCopie) }
& dotnet @options
if ($LASTEXITCODE -eq 3) {   # ImportRefuse (Outils\Repetition\Program.cs)
    $enPlace = Get-ServeurDev
    $reste = if ($enPlace) { "celui qui tourne sur $adresse (pid $($enPlace.Id)) reste en service" } else { "aucun ne tourne sur $adresse" }
    throw "IMPORT REFUSE : des tables neuves seraient vides ou incompletes (la raison est juste au-dessus). Le serveur de ce code n'est pas lance ; $reste."
}
if ($LASTEXITCODE -ne 0) { throw "Les donnees de developpement ne sont pas pretes (code $LASTEXITCODE) : voir les lignes au-dessus." }
if ($fichierCopie -and (Test-Path $fichierCopie)) {
    # Le port 5080 est celui de l'application de l'utilisateur : le serveur de la copie, sur ses propres bases, le remplacerait.
    if ($Port -eq 5080) { throw "Cette copie de travail a son jeu a part ($fichierCopie) : passer -Port <autre que 5080>, ou .\verifier-copie.ps1." }
    $fichierDonnees = $fichierCopie
}
$d = Get-Content $fichierDonnees -Raw | ConvertFrom-Json

# Un seul relais par Autowin : celui du dossier principal, pour le serveur de l'utilisateur. Une copie de travail n'en lance pas, mais
# le serveur du 5080 qu'elle relancerait garde la cle.
$relaisIci = $Port -eq 5080 -and -not $fichierCopie -and -not $env:RIGV3_DONNEES_DEV -and
    -not [Environment]::GetEnvironmentVariable('RIGV3_JARVITEL_CLE', 'User')
$cleRelais = if ($Port -eq 5080) { (Get-ReglagesRelais).cle }
if ($relaisIci -and -not $cleRelais) {
    $octets = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($octets)
    $cleRelais = [Convert]::ToBase64String($octets)
    Set-ReglagesRelais $cleRelais @()
}

# --- 3. Le serveur V3 sur la base commune ------------------------------------------------
# Lance $Programme $Arguments dans $Dossier, fenetre cachee, HORS de la session qui appelle ce script, avec
# l'environnement de CE processus plus $Variables (que CE processus ne garde pas). Rend le pid du processus lance.
# Par WMI (Win32_Process.Create), le processus a pour parent le service WMI : il n'entre pas dans le Job de l'appelant.
# fix-ok: lance par Start-Process, le serveur etait l'enfant de l'appelant, donc dans son Job ; une session d'agent
# Autowin est un Job qui tue ses processus a sa fermeture : relance a 10h39 le 2026-11-25 (conv-2155), il est mort a
# 10h48 avec elle, l'ancien deja arrete, le port 5080 vide. Banc LanceursCheck : rouge par Start-Process, vert ainsi.
# Win32_ProcessStartup.EnvironmentVariables REMPLACE tout le bloc (mesure : 4 variables, sans Path) : il est recopie.
function Start-HorsSession([string]$Programme, [string]$Arguments, [string]$Dossier, [hashtable]$Variables = @{}) {
    $bloc = @{}   # insensible a la casse, comme l'environnement de Windows
    foreach ($v in Get-ChildItem Env:) { $bloc[$v.Name] = $v.Value }
    foreach ($k in $Variables.Keys) { $bloc[$k] = $Variables[$k] }
    $noms = [string[]]@($bloc.Keys)
    [Array]::Sort($noms, [StringComparer]::OrdinalIgnoreCase)   # l'ordre d'un bloc d'environnement Windows
    $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{
        ShowWindow = [uint16]0; EnvironmentVariables = [string[]]@($noms | ForEach-Object { "$_=$($bloc[$_])" }) }
    $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine = "`"$((Get-Command $Programme).Source)`" $Arguments"; CurrentDirectory = $Dossier; ProcessStartupInformation = $startup }
    if ($r.ReturnValue -ne 0) { throw "Lancement de $Programme refuse par Win32_Process.Create (code $($r.ReturnValue))." }
    return [int]$r.ProcessId
}

function Get-EnvServeur([string]$Environnement) {
    $variables = @{   # pour le serveur seul : l'app n'herite pas de la chaine sa
        'ConnectionStrings__RigV3'  = "Server=$($d.serveur);Database=$($d.commune);User ID=sa;Password=$mdp;TrustServerCertificate=True"
        'Greffes__Authentification' = "User ID=sa;Password=$mdp;TrustServerCertificate=True"   # serveur et base : au catalogue
        'ASPNETCORE_ENVIRONMENT'    = $Environnement
        # Jamais une feuille depuis des donnees de dev, meme si le poste porte ce reglage : ses imprimantes sont celles des bureaux (conv-3132).
        'Impression__Mode'          = 'Simulee'
    }
    if ($cleRelais) { $variables['Jarvitel__CleRelais'] = $cleRelais }
    return $variables
}

# Construit le serveur dans un dossier NEUF (celui du serveur en cours est verrouille par sa dll), PUIS arrete
# l'ancien (le notre seul : Stop-ServeurDev), PUIS demarre le neuf : la coupure ne dure que son demarrage.
# Rend $null si la compilation echoue : l'ancien serveur, pas encore arrete, reste alors en service.
function Start-ServeurDev {
    $neuf = Join-Path $reglages ('serveur-dev-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    $dll = Join-Path $neuf 'RigV3.Serveur.dll'
    Ecrire "Compilation du serveur dans $neuf ..."
    & dotnet build (Join-Path $racine 'Serveur\RigV3.Serveur.csproj') -o $neuf -v q -nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { Remove-Item $neuf -Recurse -Force -ErrorAction SilentlyContinue; return $null }

    $ancien = Get-ServeurDev
    Stop-ServeurDev
    $coupe = Get-Date
    $env_serveur = Get-EnvServeur 'Development'   # RIGV3_COMPTE ecoute
    # Par cmd, qui ecrit le journal : le serveur ne tient pas les canaux de CE processus, sinon un appelant qui lit la
    # sortie du script (pipe, Tee-Object, un lanceur) attend la fin du serveur, c'est-a-dire jamais (mesure le 2026-11-24 :
    # 14 s bloquees sur un processus de 15 s, 0 s par cmd).
    # Un journal par port : le cmd du 5080 tient serveur-dev.log en ecriture tant que
    # son serveur vit, et le cmd d'un autre port, qui ne pouvait pas y rediriger, mourait sans rien dire (2026-11-25).
    $journal = Join-Path $reglages $(if ($Port -eq 5080) { 'serveur-dev.log' } else { "serveur-dev-$Port.log" })
    $pidCmd = Start-HorsSession 'cmd.exe' "/c `"dotnet `"$dll`" --urls $adresse 1>`"$journal`" 2>`"$journal.err`"`"" $neuf $env_serveur
    $sante = $null
    for ($i = 0; $i -lt 60; $i++) {
        $sante = Get-Sante
        if ($sante -or -not (Get-Process -Id $pidCmd -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (-not $sante -or $sante.etat -ne 'ok') {
        throw "Le serveur ne repond pas sur $adresse (etat : $($sante.etat) $($sante.detail)). Journal : $journal (et $journal.err)"
    }
    $coupure = [math]::Round(((Get-Date) - $coupe).TotalSeconds, 1)

    # Les sorties des serveurs precedents, sauf celles qu'un dotnet charge encore (un serveur d'un autre port). Un
    # fichier encore tenu (antivirus, cmd qui se termine) reste : la relance suivante le reprend.
    $enService = @(Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" -ErrorAction SilentlyContinue | ForEach-Object { $_.CommandLine })
    foreach ($sortie in Get-ChildItem $reglages -Directory -Filter 'serveur-dev*') {
        if ($sortie.FullName -eq $neuf -or ($enService -like "*$($sortie.FullName)\*")) { continue }
        # Un autre fil le construit peut-etre encore : son serveur n'est pas lance. fix-ok: cause mesuree le 22/12/2026 (conv-3097), trois
        # demarrages de suite morts sur « RigV3.Contrats introuvable », leur dossier vide par le serveur d'une autre copie.
        if ($sortie.CreationTime -gt (Get-Date).AddMinutes(-30)) { continue }
        Remove-Item $sortie.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
    $commit = if ("$($sante.version)" -match '\+([0-9a-fA-F]{7})') { $Matches[1] } else { "version $($sante.version)" }
    return [pscustomobject]@{ pid = (Get-ServeurDev).Id; sante = $sante; commit = $commit; coupure = $(if ($ancien) { $coupure } else { $null }) }
}

$sante = Get-Sante
if ($sante -and $sante.base -eq $d.commune) {
    $code = Test-CodeServeur $sante.version $racine
    $court = if ($code.commit) { $code.commit.Substring(0, 7) } else { '?' }
    if ($code.etat -eq 'a-jour' -and $relaisIci -and (Get-ServeurDev) -and -not (Test-CleRelais $adresse $cleRelais)) {
        $lance = Start-ServeurDev
        if ($lance) { Ecrire "Serveur relance avec la cle du relais Jarvitel (pid $($lance.pid), coupure $($lance.coupure) s)." Cyan }
        else { Ecrire 'Attention : Jarvitel reste injoignable, la compilation du serveur a echoue (lignes au-dessus).' Yellow }
    } elseif ($code.etat -eq 'a-jour') {
        Ecrire "Serveur deja lance sur $adresse (base $($sante.base), code a jour : $court)."
    } elseif ($code.etat -eq 'illisible') {
        Ecrire "Attention : serveur repris tel quel sur $adresse (base $($sante.base)), son code n'est pas verifie : $($code.raison)." Yellow
    } elseif (-not (Get-ServeurDev)) {
        Ecrire ("Attention : serveur de dev perime ($court) sur $adresse, mais il n'a pas ete lance par ce script : il n'est pas arrete. " +
            "L'arreter soi-meme puis relancer, ou passer -Port <autre>.") Yellow
    } else {
        $lance = Start-ServeurDev
        if ($lance) { Ecrire "Serveur de dev perime ($court) : relance sur $($lance.commit) (pid $($lance.pid), coupure $($lance.coupure) s)." Cyan }
        else { Ecrire "Attention : serveur de dev perime ($court), mais sa compilation a echoue (lignes au-dessus) : l'ancien reste en service." Yellow }
    }
} else {
    if ($sante -and -not (Get-ServeurDev)) { throw "Le port $Port est pris par un autre serveur (base '$($sante.base)') : passer -Port <autre>." }
    $lance = Start-ServeurDev   # le notre, sur un jeu precedent, n'est arrete qu'une fois le neuf compile
    if (-not $lance) { throw 'La compilation du serveur a echoue.' }
    Ecrire "Serveur lance sur $adresse (pid $($lance.pid), base $($lance.sante.base), $($lance.sante.migrationsJouees) migrations, code $($lance.commit))."
}

# --- 3 bis. Le partage aux collegues -----------------------------------------------------
# Meme dll que le serveur du 5080 : il ne se compile pas, et suit les migrations jouees plus haut.
function Start-Partage {
    # Une fenetre SQL en cours (fenetre-sql.ps1) eteindrait la base a sa fin : sans son repere, elle la laisse allumee.
    Remove-Item (Join-Path $reglages 'sql-fenetre.txt') -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $reglages 'sql-allumee.txt') -ErrorAction SilentlyContinue   # son nom depuis le 30/12/2026
    $carte = Get-NetConnectionProfile | Where-Object NetworkCategory -eq 'DomainAuthenticated' | Select-Object -First 1
    $ip = if ($carte) { (Get-NetIPAddress -InterfaceIndex $carte.InterfaceIndex -AddressFamily IPv4 | Select-Object -First 1).IPAddress }
    if (-not $ip) { throw "Partage impossible : ce poste n'est pas sur le reseau d'Amitel." }
    $partage = "http://${ip}:$portPartage"
    $source = Get-ServeurDev
    if (-not $source) { throw "Partage impossible : le serveur de $adresse n'a pas ete lance par ce script." }
    # Le moteur de la recherche dans les greffes, eteint avec Docker le 29/12/2026 : chaque recherche des collegues rendait
    # 503 (conv-3304). Son index est deja charge, le conteneur suffit ; absent, recherche-nationale.ps1 le cree.
    if ((Invoke-Docker @('start', 'rigv3-recherche') 60).code -ne 0) {
        Ecrire 'Attention : la recherche dans les greffes ne marchera pas, son moteur ne demarre pas (.\recherche-nationale.ps1).' Yellow
    }
    $dll = [regex]::Match((Get-CimInstance Win32_Process -Filter "ProcessId=$($source.Id)").CommandLine, '[A-Za-z]:\\[^"]*RigV3\.Serveur\.dll').Value
    $enCours = Get-ServeurDev ([regex]::Escape($partage))
    if ($enCours -and (Get-CimInstance Win32_Process -Filter "ProcessId=$($enCours.Id)").CommandLine.Contains($dll) -and (Get-Sante $partage).base -eq $d.commune -and
        (-not $cleRelais -or (Test-CleRelais $partage $cleRelais))) {
        Ecrire "Donnees deja partagees sur $partage."; return
    }
    Stop-Partage
    $variables = Get-EnvServeur 'Production'
    # Ce que appsettings.Development.json regle pour le greffe 3801, et que Production ne lit pas.
    $variables['RechercheNationale__NomDansIndex__3801'] = 'DEV'
    $variables['AnalyseDepots__Pieces__Greffes__3801'] = '9995'
    $variables['AnalyseDepots__Signature__Active'] = 'true'
    $journal = Join-Path $reglages "serveur-dev-$portPartage.log"
    $null = Start-HorsSession 'cmd.exe' "/c `"dotnet `"$dll`" --urls $partage 1>`"$journal`" 2>`"$journal.err`"`"" (Split-Path $dll) $variables
    for ($i = 0; $i -lt 60 -and (Get-Sante $partage).etat -ne 'ok'; $i++) { Start-Sleep -Milliseconds 500 }
    if ((Get-Sante $partage).etat -ne 'ok') { throw "Le partage ne repond pas sur $partage. Journal : $journal (et $journal.err)" }
    Ecrire "Donnees partagees sur $partage : chaque collegue y entre par sa session Windows." Cyan
}
if ($Partager) {
    if ($Port -ne 5080) { throw '-Partager partage le serveur du port 5080 : ne pas passer -Port.' }
    Start-Partage
} elseif ($Port -eq 5080 -and (Get-ServeurDev $motifPartage)) {
    # Le partage ne retient pas l'application de ce poste : son echec est dit, elle s'ouvre quand meme.
    try { Start-Partage } catch { Ecrire "Attention : les collegues n'ont plus les donnees. $($_.Exception.Message)" Yellow }
}

# --- 3 ter. Le relais Jarvitel ------------------------------------------------------------
# Relance si ses serveurs ont change (partage ouvert, ferme, autre adresse) ou si son code est plus recent que lui.
function Start-RelaisJarvitel {
    $partage = Get-ServeurDev $motifPartage
    $jumeaux = @(if ($partage) { [regex]::Match((Get-CimInstance Win32_Process -Filter "ProcessId=$($partage.Id)").CommandLine, $motifPartage).Value })
    $relais = Join-Path $racine 'Outils\Jarvitel\relais.mjs'
    $chercher = { Get-CimInstance Win32_Process -Filter "Name='node.exe'" | Where-Object { "$($_.CommandLine)".IndexOf($relais, [StringComparison]::OrdinalIgnoreCase) -ge 0 } | Select-Object -First 1 }
    $enCours = & $chercher
    $connus = Get-ReglagesRelais
    if ($enCours -and $connus.serveur -eq $adresse -and (@($connus.jumeaux) -join ',') -eq ($jumeaux -join ',') -and
        $enCours.CreationDate -gt (Get-Item $relais).LastWriteTime) { Ecrire "Relais Jarvitel deja lance (pid $($enCours.ProcessId))."; return }
    if ($enCours) { & $lanceurRelais -Arreter }
    Set-ReglagesRelais $cleRelais $jumeaux
    $null = Start-HorsSession 'powershell.exe' "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$lanceurRelais`" -EnFond" $racine @{
        RIGV3_SERVEUR = $adresse; RIGV3_SERVEURS_JUMEAUX = $jumeaux -join ','; RIGV3_JARVITEL_CLE = $cleRelais }
    for ($i = 0; $i -lt 20 -and -not ($enCours = & $chercher); $i++) { Start-Sleep -Milliseconds 500 }
    if (-not $enCours) { throw "le relais ne demarre pas. Journal : $(Split-Path $reglagesRelais)\relais-*.log" }
    Ecrire "Relais Jarvitel lance (pid $($enCours.ProcessId)) : $((@($adresse) + $jumeaux) -join ', ')." Cyan
}
if ($relaisIci) {
    try { Start-RelaisJarvitel } catch { Ecrire "Attention : Jarvitel ne repondra pas, $($_.Exception.Message)" Yellow }
}

# --- 4. L'application : les variables qu'elle lit ----------------------------------------
$env:RIGV3_SERVEUR = $adresse
$env:RIGV3_COMPTE = $d.compte
$env:RIGV3_GREFFES = $d.greffe
$env:RIGV3_COMMUNE = $d.commune   # verifier-copie.ps1 la compare a celle du serveur avant de lancer l'application
Ecrire "Greffe $($d.greffe) ($($d.nomGreffe)), agent $($d.compte) ($($d.nomAgent)) -- donnees du $($d.prepareesLe)." Cyan

if ($Lancer) {
    $exe = Join-Path $racine 'bin\Debug\net10.0-windows\RigV3Desktop.exe'
    if (-not (Test-Path $exe)) { throw "$exe absent : lancer d'abord .\lancer.ps1 (ou .\dev.ps1 -DonneesDev)." }
    Start-Process $exe
}
