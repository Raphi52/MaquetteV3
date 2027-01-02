using System.Diagnostics;
using System.Runtime.InteropServices;

// ============================================================
// LES LANCEURS SUR LES DONNEES DE DEVELOPPEMENT (2026-11-24, conv-2122 ; docs/reconstruction/architecture.md,
// « Travailler sur les données de développement »).
//  1. dev.ps1 et lancer.ps1 preparent les donnees de dev PAR DEFAUT, -Demo les retire (variables RIGV3_* comprises).
//  2. Ils le font AVANT de fermer l'instance ouverte : Docker arrete, l'utilisateur garde sa fenetre.
//  3. dev.ps1 lance comme l'utilisateur, Docker injoignable (contexte docker absent, pose pour CE processus seulement) :
//     code 1, la cause dite (« demarrer Docker Desktop »), le recours (-Demo), et rien de lance (ni Vite ni l'app).
//  3 bis. Docker FIGE (2026-12-20, conv-3000) : « docker ps » ne rend jamais la main. dev.ps1 l'attendait sans fin, muet ;
//     il dit maintenant la cause en moins d'une minute. Et le SQL qui repond deja n'a pas besoin de Docker : pas d'attente.
// Contre-epreuves faites le 2026-11-24 : ordre d'avant remis (fermeture puis donnees) -> rouge ; appel de docker en
// 'Stop' remis dans donnees-dev.ps1 -> rouge (le texte brut de docker a la place du message). Le 2026-12-20 : le
// donnees-dev.ps1 d'avant (docker ps sans delai) -> 3 bis rouge, delai du banc depasse.
//  9. Un import refuse ne coupe rien (2026-12-23, lot 25 du plan-ed72ac5b) : donnees-dev.ps1 s'arrete en erreur, le dit, et le serveur qui tourne reste ;
//     verifier-copie.ps1 laisse la verification d'avant ouverte. Joues en entier, avec un vrai processus serveur et de faux dotnet et bureau cache.
// ============================================================

// Ce programme tient aussi le role du serveur en place (9) : copie sous le nom RigV3.Serveur.dll, il repond a /sante jusqu'a ce qu'on l'arrete.
if (args is ["--urls", { } adresseServeur]) return await FauxServeurAsync(new Uri(adresseServeur));

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string AppelDonnees = "'donnees-dev.ps1')";
const string Fermeture = "Get-Process -Name 'RigV3Desktop'";
foreach (var script in new[] { "dev.ps1", "lancer.ps1" })
{
    var texte = File.ReadAllText(Path.Combine(racine, script));
    var appel = texte.IndexOf(AppelDonnees, StringComparison.Ordinal);
    var fermeture = texte.IndexOf(Fermeture, StringComparison.Ordinal);
    Exiger(texte.Contains("param([switch]$Demo)") && texte.Contains("if (-not $Demo)") && appel > 0
           && texte.Contains("Remove-Item Env:RIGV3_SERVEUR, Env:RIGV3_COMPTE, Env:RIGV3_GREFFES"),
        $"{script} : les donnees de dev par defaut (donnees-dev.ps1 sauf -Demo), -Demo retire RIGV3_SERVEUR, RIGV3_COMPTE et RIGV3_GREFFES");
    Exiger(appel > 0 && fermeture > 0 && appel < fermeture,
        $"{script} : les donnees sont preparees AVANT de fermer l'instance ouverte (appel au caractere {appel}, fermeture au {fermeture}) -- " +
        "Docker arrete, l'utilisateur garde sa fenetre");
}

// Le contexte docker absent doit vraiment rendre docker injoignable : sinon dev.ps1 irait jusqu'au bout (serveur,
// fermeture de l'instance, Vite). Le banc s'arrete alors sans le lancer. Le SQL aussi : un SQL qui repond se passe de
// Docker (donnees-dev.ps1, Start-SqlDev) ; RIGV3_SQL le cherche sur le port 1 de la boucle locale, ou rien n'ecoute.
const string ContexteAbsent = "rigv3-banc-lanceurs-absent";
const string SqlAbsent = "Server=127.0.0.1,1;User ID=sa;Password=banc";
var (codeDocker, _) = await LancerAsync("docker", ["ps"], TimeSpan.FromSeconds(30));
var (codeAbsent, _) = await LancerAsync("docker", ["--context", ContexteAbsent, "ps"], TimeSpan.FromSeconds(30));
Exiger(codeAbsent != 0, $"docker --context {ContexteAbsent} ps echoue (code {codeAbsent} ; docker du poste : code {codeDocker}) : dev.ps1 peut etre lance sans risque");
string Debut(string sortie) => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(4));
if (codeAbsent != 0)
{
    var (code, sortie) = await LancerAsync("powershell.exe",
        ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(racine, "dev.ps1")], TimeSpan.FromSeconds(120),
        new() { ["DOCKER_CONTEXT"] = ContexteAbsent, ["RIGV3_SQL"] = SqlAbsent });
    Exiger(code == 1 && sortie.Contains("Donnees de developpement indisponibles") && sortie.Contains("demarrer Docker Desktop")
           && sortie.Contains(@".\dev.ps1 -Demo") && !sortie.Contains("Vite") && !sortie.Contains("mode developpement"),
        $"dev.ps1 sans option, Docker injoignable : code {code}, la cause et le recours dits, ni Vite ni l'app lances -- « {Debut(sortie)} »");
}

// 3 bis. Docker FIGE : un faux docker, premier du PATH, qui ne rend jamais la main (comme le vrai le 20/12/2026, moteur de
// Docker Desktop muet depuis le matin). SQL absent : dev.ps1 doit le dire, vite, sans rien lancer.
var fige = Path.Combine(Path.GetTempPath(), "rigv3-banc-docker-fige-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    Directory.CreateDirectory(fige);
    File.WriteAllText(Path.Combine(fige, "docker.cmd"), "@ping -n 300 127.0.0.1 >nul\r\n");
    var cheminFige = fige + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
    var chrono = Stopwatch.StartNew();
    var (code, sortie) = await LancerAsync("powershell.exe",
        ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(racine, "dev.ps1")], TimeSpan.FromSeconds(120),
        new() { ["PATH"] = cheminFige, ["RIGV3_SQL"] = SqlAbsent });
    Exiger(code == 1 && chrono.Elapsed < TimeSpan.FromSeconds(60) && sortie.Contains("Docker ne repond plus")
           && sortie.Contains("redemarrer Docker Desktop") && sortie.Contains(@".\dev.ps1 -Demo")
           && !sortie.Contains("Vite") && !sortie.Contains("mode developpement"),
        $"dev.ps1 sans option, Docker fige et SQL absent : code {code} en {chrono.Elapsed.TotalSeconds:0} s (moins de 60 attendus), " +
        $"la cause et le recours dits, ni Vite ni l'app lances -- « {Debut(sortie)} »");

    // Le SQL repond : Docker n'est pas interroge. Start-SqlDev, lue dans donnees-dev.ps1, avec ce meme docker fige et un
    // Test-SqlDev qui dit oui ; l'entree qui le fait tomber : un « docker ps » avant la connexion (20 s d'attente puis l'erreur).
    var harnaisSql = Path.Combine(fige, "harnais.ps1");
    File.WriteAllText(harnaisSql, """
        param([string]$Script)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -in 'Invoke-Docker', 'Start-SqlDev') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        function Test-SqlDev { $true }
        function Ecrire { }
        $chrono = [Diagnostics.Stopwatch]::StartNew()
        try { Start-SqlDev; "sql=pret en $([int]$chrono.Elapsed.TotalSeconds) s" } catch { "sql=erreur $($_.Exception.Message)" }
        """);
    var (codeSql, luSql) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisSql,
        "-Script", Path.Combine(racine, "donnees-dev.ps1")], TimeSpan.FromSeconds(60), new() { ["PATH"] = cheminFige });
    var ligneSql = luSql.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(l => l.StartsWith("sql="));
    Exiger(ligneSql is "sql=pret en 0 s" or "sql=pret en 1 s",
        $"donnees-dev.ps1, Start-SqlDev : le SQL repond, Docker fige n'est pas attendu (lu : « {ligneSql ?? $"rien, code {codeSql} : {Debut(luSql)}"} »)");
}
finally { try { Directory.Delete(fige, recursive: true); } catch (IOException) { } }

// 5. verifier-copie.ps1 (conv-2689, 17/12/2026) refuse l'agent de l'utilisateur AVANT de rien compiler ni lancer : ses onglets et
// sa grille suivraient. Un donnees-dev.json et un Autowin postiches : ni Docker, ni bureau cache.
// RIGV3_DONNEES_DEV vide : posee par qui a son jeu a lui, elle passait devant le postiche, et le script partait pour de vrai (delai de 60 s, 26/12/2026).
var poste = Path.Combine(Path.GetTempPath(), "rigv3-banc-verifier-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    Directory.CreateDirectory(Path.Combine(poste, "RigV3"));
    Directory.CreateDirectory(Path.Combine(poste, "scripts"));
    File.WriteAllText(Path.Combine(poste, "RigV3", "donnees-dev.json"), "{\"compte\":\"AGENT.DU.POSTE\"}");
    File.WriteAllText(Path.Combine(poste, "scripts", "hdesk-lancer.ps1"), "throw 'lance'");
    foreach (var (options, attendu) in new[] { (Array.Empty<string>(), "Passer -Compte"), (["-Compte", "agent.du.poste"], "est l'agent de l'utilisateur"),
        // Rouvrir (conv-3074, 22/12/2026) garde le serveur de la seance : sans seance ouverte, rien ne se lance ni ne se ferme.
        (["-Rouvrir"], "Rien a rouvrir"), (["-Plantage"], "se passe avec -Rouvrir") })
    {
        var (code, sortie) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(racine, "verifier-copie.ps1"),
            "-Fil", "banc-lanceurs", "-Autowin", poste, .. options], TimeSpan.FromSeconds(60), new() { ["LOCALAPPDATA"] = poste, ["RIGV3_DONNEES_DEV"] = "" });
        Exiger(code == 1 && sortie.Contains(attendu) && !sortie.Contains("lance'"), $"verifier-copie.ps1 {string.Join(' ', options)} : code {code}, « {sortie.Split('\n')[0].Trim()} »");
    }
}
finally { Directory.Delete(poste, recursive: true); }

// 9. Un port par copie (lot 43, 22/12/2026) : deux verifier-copie.ps1 lances ensemble prenaient tous deux le 5101 (le serveur
// n'ecoute qu'apres la preparation), et l'application du premier parlait au serveur du second. Le VRAI script est copie dans des
// dossiers jetables et joue en entier : faux dotnet, faux donnees-dev.ps1 qui « prepare » 4 s avant d'ecouter, faux serveur
// /sante, faux bureau cache. Ports a partir de 5901 : jamais ceux d'une vraie verification. Chaque copie a SON dossier temporaire (conv-3092,
// 24/12/2026) : les lots le deplacent sur D:, et la reserve des ports rangee dedans ne se voyait plus d'une copie a l'autre.
var ports = Path.Combine(Path.GetTempPath(), "rigv3-banc-ports-" + Guid.NewGuid().ToString("N")[..8]);
var copiesPorts = new List<string>();
try
{
    var reserves = Path.Combine(ports, "Temp", "rigv3-ports");
    foreach (var d in new[] { "bin", "RigV3", "autowin/scripts" }) Directory.CreateDirectory(Path.Combine(ports, d));
    File.WriteAllText(Path.Combine(ports, "bin", "dotnet.cmd"), "@exit /b 0\r\n");
    File.WriteAllText(Path.Combine(ports, "RigV3", "donnees-dev.json"), "{\"compte\":\"AGENT.DU.POSTE\"}");
    File.WriteAllText(Path.Combine(ports, "autowin", "scripts", "hdesk-lancer.ps1"), "$null = New-Item (Join-Path $PSScriptRoot \"lancement-$PID\"); exit 0");   // un fichier par lancement : deux copies ensemble
    int Lancements() => Directory.GetFiles(Path.Combine(ports, "autowin", "scripts"), "lancement-*").Length;
    string Copie(string nom)
    {
        var d = Path.Combine(ports, nom);
        Directory.CreateDirectory(d);
        Directory.CreateDirectory(Path.Combine(ports, "temp-" + nom));
        File.Copy(Path.Combine(racine, "verifier-copie.ps1"), Path.Combine(d, "verifier-copie.ps1"));
        File.WriteAllText(Path.Combine(d, "serveur.ps1"), """
            param([int]$Port, [string]$Base)
            $l = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $Port); $l.Start()
            while ($true) {
                $c = $l.AcceptTcpClient(); $s = $c.GetStream(); $null = $s.Read((New-Object byte[] 4096), 0, 4096)
                $corps = '{"etat":"ok","base":"' + $Base + '"}'
                $o = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Type: application/json`r`nContent-Length: $($corps.Length)`r`nConnection: close`r`n`r`n$corps")
                $s.Write($o, 0, $o.Length); $c.Close()
            }
            """);
        File.WriteAllText(Path.Combine(d, "donnees-dev.ps1"), """
            param([int]$Port, [switch]$Arreter)
            $note = Join-Path $PSScriptRoot 'serveur.pid'
            if ($Arreter) { Add-Content (Join-Path $PSScriptRoot 'arrets.txt') $Port; Stop-Process -Id (Get-Content $note) -Force -ErrorAction SilentlyContinue; return }
            Start-Sleep -Seconds 4   # la preparation : le port n'est pas encore ecoute
            $commune = "commune-$(Split-Path $PSScriptRoot -Leaf)"
            $servie = if ($env:BANC_BASE_SERVIE) { $env:BANC_BASE_SERVIE } else { $commune }
            $p = Start-Process powershell.exe -PassThru -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\serveur.ps1`" $Port $servie"
            Set-Content $note $p.Id
            $limite = (Get-Date).AddSeconds(30)
            while (-not (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)) {
                if ((Get-Date) -gt $limite) { throw "faux serveur muet sur $Port" }
                Start-Sleep -Milliseconds 200
            }
            $env:RIGV3_COMMUNE = $commune
            """);
        copiesPorts.Add(d);
        return d;
    }
    Task<(int Code, string Sortie)> Verifier(string copie, string[] options, string baseServie = "") => LancerAsync("powershell.exe",
        ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(copie, "verifier-copie.ps1"), "-Fil", "banc-" + Path.GetFileName(copie),
         "-Autowin", Path.Combine(ports, "autowin"), "-PremierPort", "5901", .. options], TimeSpan.FromSeconds(90), new()
        {
            ["PATH"] = Path.Combine(ports, "bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["TEMP"] = Path.Combine(ports, "temp-" + Path.GetFileName(copie)), ["LOCALAPPDATA"] = ports, ["APPDATA"] = ports,
            ["RIGV3_DONNEES_DEV"] = "", ["BANC_BASE_SERVIE"] = baseServie,
        });
    string Note(string copie, string fichier)
    {
        var f = Path.Combine(ports, "temp-" + Path.GetFileName(copie), "rigv3-verif-chat-banc-" + Path.GetFileName(copie), fichier);
        return File.Exists(f) ? File.ReadAllText(f).Trim() : "";
    }
    bool Ecoute(string port) => System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => $"{e.Port}" == port);
    string Reservation(string port) { var f = Path.Combine(reserves, port); return File.Exists(f) ? File.ReadAllText(f) : ""; }
    string Ligne(string sortie, string motif) => sortie.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(l => l.Contains(motif)) ?? Debut(sortie);
    string[] agent = ["-Compte", "AGENT.DU.BANC"];

    // Deux copies EN MEME TEMPS.
    var (a, b) = (Copie("a"), Copie("b"));
    var deux = await Task.WhenAll(Verifier(a, agent), Verifier(b, agent));
    var (portA, portB) = (Note(a, "port.txt"), Note(b, "port.txt"));
    Exiger(deux.All(r => r.Code == 0) && portA != "" && portB != "" && portA != portB,
        $"verifier-copie.ps1, deux copies lancees ensemble : deux ports differents (a : {portA}, b : {portB} ; codes {deux[0].Code}, {deux[1].Code} « {Debut(deux[0].Code != 0 ? deux[0].Sortie : deux[1].Sortie)} »)");

    // -Fermer : le processus qui ecoute n'est pas celui note au demarrage -> rien n'est arrete.
    var noteA = Path.Combine(ports, "temp-a", "rigv3-verif-chat-banc-a", "serveur.txt");
    if (File.Exists(noteA)) File.WriteAllText(noteA, Environment.ProcessId.ToString());
    var (codeF, luF) = await Verifier(a, ["-Fermer"]);
    Exiger(codeF == 0 && !File.Exists(Path.Combine(a, "arrets.txt")) && Ecoute(portA) && luF.Contains("n'est pas arrete"),
        $"verifier-copie.ps1 -Fermer, le port {portA} est ecoute par un autre processus que celui lance ici : rien n'est arrete -- « {Ligne(luF, "arrete")} »");
    // Son jumeau : le processus note est bien celui qui ecoute -> arrete, port libere.
    (codeF, luF) = await Verifier(b, ["-Fermer"]);
    var arretsB = Path.Combine(b, "arrets.txt");
    Exiger(codeF == 0 && File.Exists(arretsB) && File.ReadAllText(arretsB).Trim() == portB && Reservation(portB) == "",
        $"verifier-copie.ps1 -Fermer, le serveur lance ici : arrete (port {portB}) et sa reservation liberee (code {codeF} « {Debut(luF)} »)");

    // Le port note a ete repris par une AUTRE copie : son serveur n'est pas arrete, sa reservation reste.
    var c = Copie("c");
    var (codeC, luC) = await Verifier(c, agent);
    var portC = Note(c, "port.txt");
    var autre = "{\"pid\":1,\"debut\":0,\"copie\":\"D:\\\\autre-copie\",\"id\":\"chat-autre\"}";
    if (portC != "") File.WriteAllText(Path.Combine(reserves, portC), autre);
    (codeF, luF) = await Verifier(c, ["-Fermer"]);
    Exiger(codeC == 0 && codeF == 0 && !File.Exists(Path.Combine(c, "arrets.txt")) && Ecoute(portC) && Reservation(portC) == autre && luF.Contains(@"D:\autre-copie"),
        $"verifier-copie.ps1 -Fermer, le port {portC} est reserve par une autre copie : ni arret ni liberation -- « {Ligne(luF, "arrete")} » ({Debut(luC)})");

    // Reserve mais pas encore ecoute, par un processus vivant : saute. Reservation d'un processus mort : reprise.
    foreach (var f in Directory.Exists(reserves) ? Directory.GetFiles(reserves) : []) File.Delete(f);
    TuerFauxServeurs();
    var mort = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true })!;
    mort.WaitForExit();
    Directory.CreateDirectory(reserves);
    var vivante = $"{{\"pid\":{Environment.ProcessId},\"debut\":{Process.GetCurrentProcess().StartTime.ToFileTimeUtc()},\"copie\":\"D:\\\\autre-copie\",\"id\":\"chat-autre\"}}";
    File.WriteAllText(Path.Combine(reserves, "5901"), vivante);
    File.WriteAllText(Path.Combine(reserves, "5902"), $"{{\"pid\":{mort.Id},\"debut\":1,\"copie\":\"D:\\\\morte\",\"id\":\"chat-morte\"}}");
    var d9 = Copie("d");
    var (codeD, luD) = await Verifier(d9, agent);
    Exiger(codeD == 0 && Note(d9, "port.txt") != "5901" && Reservation("5901") == vivante,
        $"verifier-copie.ps1, port 5901 reserve par un processus vivant et pas encore ecoute : saute (lu : {Note(d9, "port.txt")}, code {codeD})");
    Exiger(codeD == 0 && Note(d9, "port.txt") == "5902" && !Reservation("5902").Contains("morte"),
        $"verifier-copie.ps1, port 5902 reserve par un processus mort : reservation reprise (lu : {Note(d9, "port.txt")}, « {Debut(luD)} »)");

    // Le serveur du port n'est pas celui de cette copie : arret avant de lancer l'application (jumeau : les quatre lancements ci-dessus).
    var avant = Lancements();
    var e9 = Copie("e");
    var (codeE, luE) = await Verifier(e9, agent, baseServie: "commune-d-une-autre");
    var apres = Lancements();
    Exiger(codeE == 1 && luE.Contains("commune-d-une-autre") && avant == 4 && apres == avant,
        $"verifier-copie.ps1, le serveur du port sert la base d'une autre copie : code {codeE}, application non lancee ({apres - avant} lancement, {avant} avant) -- « {Ligne(luE, "celui de cette copie")} »");

    void TuerFauxServeurs()
    {
        foreach (var f in copiesPorts.Select(x => Path.Combine(x, "serveur.pid")).Where(File.Exists))
            try { using var p = Process.GetProcessById(int.Parse(File.ReadAllText(f).Trim())); if (p.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } }
            catch (ArgumentException) { }
    }
}
finally
{
    foreach (var f in copiesPorts.Select(x => Path.Combine(x, "serveur.pid")).Where(File.Exists))
        try { using var p = Process.GetProcessById(int.Parse(File.ReadAllText(f).Trim())); if (p.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase)) p.Kill(); }
        catch (ArgumentException) { }
    try { Directory.Delete(ports, recursive: true); } catch (IOException) { }
}

// 4. Le serveur de dev suit le code (2026-11-25, conv-2155). Les deux fonctions sont lues DANS donnees-dev.ps1 (arbre
// syntaxique de PowerShell, rien d'autre du script ne tourne : ni Docker, ni le serveur partage du port 5080), puis
// jouees sur un depot git jetable dont chaque commit ne touche qu'un dossier.
var jetable = Path.Combine(Path.GetTempPath(), "rigv3-banc-lanceurs-" + Guid.NewGuid().ToString("N")[..8]);
var depot = Path.Combine(jetable, "depot");
try
{
    Directory.CreateDirectory(depot);
    var harnais = Path.Combine(jetable, "harnais.ps1");
    File.WriteAllText(harnais, """
        param([string]$Script, [string]$Depot, [string]$Versions)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -in 'Get-SourcesServeur', 'Test-CodeServeur') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        foreach ($v in $Versions -split ';') { "$v=$((Test-CodeServeur $v $Depot).etat)" }
        """);
    // Serveur -> Contrats -> Base : la reference de Contrats vers Base n'est vue qu'en suivant les projets de proche en proche.
    void Poser(string chemin, string texte) { var f = Path.Combine(depot, chemin); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, texte); }
    Poser("Serveur/RigV3.Serveur.csproj", """<Project Sdk="Microsoft.NET.Sdk.Web"><ItemGroup><ProjectReference Include="../Contrats/RigV3.Contrats.csproj" /></ItemGroup></Project>""");
    Poser("Contrats/RigV3.Contrats.csproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\Base\RigV3.Migrations.csproj" /></ItemGroup></Project>""");
    Poser("Base/RigV3.Migrations.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
    foreach (var f in new[] { "Serveur/Module.cs", "Contrats/Contrat.cs", "Base/migrations/m.sql", "web/src/Ecran.tsx", "Pont/Ecran.cs", "Directory.Build.props" }) Poser(f, "v1");
    async Task<string> Commit(string message)
    {
        await LancerAsync("git", ["-C", depot, "add", "-A"], TimeSpan.FromSeconds(30));
        await LancerAsync("git", ["-C", depot, "-c", "user.name=banc", "-c", "user.email=banc@rigv3.invalid", "commit", "-q", "-m", message], TimeSpan.FromSeconds(30));
        return await Tete();
    }
    async Task<string> Tete() => (await LancerAsync("git", ["-C", depot, "rev-parse", "HEAD"], TimeSpan.FromSeconds(30))).Sortie;
    async Task<Dictionary<string, string>> Etats(IEnumerable<string> versions, Dictionary<string, string>? env = null)
    {
        var (code, sortie) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnais,
            "-Script", Path.Combine(racine, "donnees-dev.ps1"), "-Depot", depot, "-Versions", string.Join(";", versions)], TimeSpan.FromSeconds(60), env);
        var etats = sortie.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains('=') && l.StartsWith("2026"))
            .Select(l => l.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        if (etats.Count == 0) Console.WriteLine($"      (harnais : code {code}, « {sortie.Split('\n').FirstOrDefault()?.Trim()} »)");
        return etats;
    }
    void Constater(Dictionary<string, string> etats, string version, string attendu, string quoi)
    {
        var lu = etats.GetValueOrDefault(version, "absent");
        Exiger(lu == attendu, $"donnees-dev.ps1, {quoi} : « {attendu} » (lu : {lu})");
    }

    await LancerAsync("git", ["-C", depot, "init", "-q"], TimeSpan.FromSeconds(30));
    var depart = await Commit("depart");
    var v = (string commit) => "2026.1.0+" + commit;

    // L'entree qui fait tomber une comparaison sur TOUT le depot : un commit qui ne touche que web\ et Pont\.
    Poser("web/src/Ecran.tsx", "v2"); Poser("Pont/Ecran.cs", "v2");
    var ecran = await Commit("ecran seul");
    var e = await Etats([v(ecran), v(depart)]);
    Constater(e, v(ecran), "a-jour", "serveur construit sur le commit en tete");
    Constater(e, v(depart), "a-jour", "seuls web\\ (React) et Pont\\ (l'ecran) ont change depuis le serveur : il n'est pas relance");

    // Chaque projet du serveur, seul : Serveur, Contrats (reference directe), Base (reference de Contrats), Directory.Build.props.
    // L'entree qui fait tomber une comparaison sur Serveur\ seul : le commit « Contrats ».
    foreach (var (fichier, quoi) in new[] {
        ("Serveur/Module.cs", "Serveur\\ a change"),
        ("Contrats/Contrat.cs", "Contrats\\ (projet reference par le serveur) a change"),
        ("Base/migrations/m.sql", "Base\\ (reference par Contrats, vu de proche en proche) a change"),
        ("Directory.Build.props", "Directory.Build.props (lu par MSBuild pour tous les projets) a change") })
    {
        var avant = await Tete();
        Poser(fichier, "v3-" + Guid.NewGuid());
        await Commit(fichier);
        Constater(await Etats([v(avant)]), v(avant), "perime", quoi + " depuis le serveur : il est relance");
    }

    // La version illisible garde le serveur tel quel (avertissement) : jumeau du « a-jour » ci-dessus, meme depot.
    var tete = await Tete();
    e = await Etats(["2026.1.0", "2026.1.0+0123456789abcdef0123456789abcdef01234567", v(tete)]);
    Constater(e, "2026.1.0", "illisible", "version sans « + » ni commit");
    Constater(e, "2026.1.0+0123456789abcdef0123456789abcdef01234567", "illisible", "commit inconnu du depot");
    Constater(e, v(tete), "a-jour", "commit en tete (jumeau des deux refus ci-dessus)");
    var sansGit = string.Join(";", Environment.SystemDirectory, Path.GetDirectoryName(Environment.SystemDirectory)!,
        Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0"));
    Constater(await Etats([v(tete)], new() { ["PATH"] = sansGit }), v(tete), "illisible", "git absent du PATH, commit en tete");
}
finally
{
    // Les objets d'un depot git sont en lecture seule sous Windows : Directory.Delete les refuse sans ce retrait.
    if (Directory.Exists(jetable))
    {
        foreach (var f in Directory.EnumerateFiles(jetable, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(jetable, recursive: true);
    }
}

// 5. Le serveur survit a la session qui l'a lance (2026-11-25, conv-2155). Relance a 10h39 depuis une session d'agent
// Autowin (un Job Windows qui tue ses processus a sa fermeture), il est mort a 10h48 avec elle : l'ancien deja arrete,
// le port 5080 est reste vide. Le banc rejoue ce cas. Start-HorsSession, lue dans donnees-dev.ps1, est appelee par un
// PowerShell que le banc a mis dans SON Job. Le banc termine ce Job, puis regarde si le processus lance vit encore et
// s'il a recu ses variables. Les entrees qui font tomber ce controle : un lancement par Start-Process (enfant de
// l'appelant, donc dans son Job : il meurt) ; un lancement par WMI qui ne recopie pas l'environnement de l'appelant
// (Win32_ProcessStartup.EnvironmentVariables REMPLACE tout le bloc : ni PATH ni dotnet).
var session = Path.Combine(Path.GetTempPath(), "rigv3-banc-session-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(session);
var lance = 0;
try
{
    var trace = Path.Combine(session, "variables.txt");
    var harnaisSession = Path.Combine(session, "harnais.ps1");
    File.WriteAllText(harnaisSession, """
        param([string]$Script, [string]$Trace)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -eq 'Start-HorsSession') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        $null = [Console]::In.ReadLine()   # le banc a mis ce processus dans son Job
        $env:RIGV3_BANC_APPELANT = 'heritee'
        $p = Start-HorsSession 'cmd.exe' "/c `"echo %RIGV3_BANC_SESSION% %RIGV3_BANC_APPELANT%>`"$Trace`"& ping -n 120 127.0.0.1 >nul`"" $env:TEMP @{ RIGV3_BANC_SESSION = 'transmise' }
        "fuite=$env:RIGV3_BANC_SESSION"
        "pid=$p"
        $null = [Console]::In.ReadLine()   # jusqu'a la fin du Job
        """);
    var lancement = new ProcessStartInfo("powershell.exe")
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisSession, "-Script", Path.Combine(racine, "donnees-dev.ps1"), "-Trace", trace })
        lancement.ArgumentList.Add(a);
    var job = Job.Creer();
    using var appelant = Process.Start(lancement)!;
    _ = appelant.StandardError.ReadToEndAsync();
    Exiger(Job.Ajouter(job, appelant), "le PowerShell qui appelle Start-HorsSession est dans le Job du banc (la session qui va se fermer)");
    appelant.StandardInput.WriteLine();
    var lignes = new List<string>();
    var lecture = Task.Run(() => { for (string? l; (l = appelant.StandardOutput.ReadLine()) != null;) { lignes.Add(l); if (l.StartsWith("pid=")) return; } });
    var lu = lecture.Wait(TimeSpan.FromSeconds(60));
    _ = int.TryParse(lignes.FirstOrDefault(l => l.StartsWith("pid="))?[4..], out lance);
    Job.Terminer(job);   // la session se ferme : tout ce qui est dans son Job meurt
    appelant.WaitForExit(10_000);
    await Task.Delay(1500);
    bool Vit(int id) { try { using var p = Process.GetProcessById(id); return !p.HasExited && p.ProcessName.Equals("cmd", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { return false; } }
    Exiger(lu && lance > 0 && Vit(lance),
        $"donnees-dev.ps1, Start-HorsSession : le processus lance (pid {lance}) vit encore apres la fin de la session qui l'a lance");
    var recu = File.Exists(trace) ? File.ReadAllText(trace).Trim() : "(aucune trace)";
    Exiger(recu == "transmise heritee",
        $"donnees-dev.ps1, Start-HorsSession : le processus lance recoit ses variables ET l'environnement de l'appelant (lu : « {recu} »)");
    var fuite = lignes.FirstOrDefault(l => l.StartsWith("fuite="))?[6..];
    Exiger(fuite == "", $"donnees-dev.ps1, Start-HorsSession : l'appelant ne garde pas les variables du serveur (lu : « {fuite ?? "absent"} ») -- l'app n'herite pas de la chaine sa");
}
finally
{
    if (lance > 0) { try { using var p = Process.GetProcessById(lance); if (p.ProcessName.Equals("cmd", StringComparison.OrdinalIgnoreCase)) p.Kill(entireProcessTree: true); } catch (ArgumentException) { } }
    try { Directory.Delete(session, recursive: true); } catch (IOException) { }
}

// 8. La base partagee ne se migre pas depuis une copie de travail (2026-12-22, conv-3057 ; JeuDeCopieCheck pour la suite) : Get-FichierCopie
// nomme le jeu a part d'une copie, jamais du dossier principal. Lue dans le script, jouee sur un depot jetable et sa copie de travail.
var copies = Path.Combine(Path.GetTempPath(), "rigv3-banc-copies-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    var (principal, copie, ailleurs) = (Path.Combine(copies, "principal"), Path.Combine(copies, "conv-9999"), Path.Combine(copies, "ailleurs"));
    foreach (var d in new[] { principal, ailleurs }) Directory.CreateDirectory(d);
    var harnaisCopie = Path.Combine(copies, "harnais.ps1");
    File.WriteAllText(harnaisCopie, """
        param([string]$Script, [string[]]$Dossiers)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -eq 'Get-FichierCopie') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        foreach ($d in $Dossiers -split ';') { "$(Split-Path $d -Leaf)=$(Get-FichierCopie $d 'C:\reglages')" }
        """);
    foreach (var arguments in new string[][] { ["-C", principal, "init", "-q"],
        ["-C", principal, "-c", "user.name=banc", "-c", "user.email=banc@rigv3.invalid", "commit", "-q", "--allow-empty", "-m", "depart"],
        ["-C", principal, "worktree", "add", "-q", "--detach", copie] })
        await LancerAsync("git", arguments, TimeSpan.FromSeconds(30));
    // GIT_CEILING_DIRECTORIES : le dossier « ailleurs » n'est dans aucun depot, meme si %TEMP% en portait un plus haut.
    var (codeCopie, lu) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisCopie,
        "-Script", Path.Combine(racine, "donnees-dev.ps1"), "-Dossiers", string.Join(";", principal, copie, ailleurs)], TimeSpan.FromSeconds(60), new() { ["GIT_CEILING_DIRECTORIES"] = copies });
    var jeux = lu.Split('\n', StringSplitOptions.TrimEntries).Where(x => x.Contains('=')).Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]);
    foreach (var (cas, attendu, quoi) in new[] { ("principal", "", "le dossier principal migre le jeu partage"), ("conv-9999", @"C:\reglages\donnees-dev-conv-9999.json", "une copie de travail nomme son jeu a part"),
                                                 ("ailleurs", "", "un dossier hors de tout depot n'en a pas") })
        Exiger(jeux.GetValueOrDefault(cas) == attendu, $"donnees-dev.ps1, Get-FichierCopie : {quoi} (lu : « {jeux.GetValueOrDefault(cas, $"rien, code {codeCopie} : {lu.Split('\n')[0]}")} »)");
}
finally
{
    foreach (var f in Directory.Exists(copies) ? Directory.EnumerateFiles(copies, "*", SearchOption.AllDirectories) : []) File.SetAttributes(f, FileAttributes.Normal);
    try { Directory.Delete(copies, recursive: true); } catch (IOException) { }
}

// 9. Un import refuse. Le script entier, sans sa connexion au SQL (Start-SqlDev, controle en 3) ; un faux dotnet, premier du PATH, rend le code que la preparation des bases
// rendrait et note ce qu'on lui demande. Le serveur en place est un vrai processus, reconnu comme le vrai : sa ligne de commande.
var refus = Path.Combine(Path.GetTempPath(), "rigv3-banc-refus-" + Guid.NewGuid().ToString("N")[..8]);
Process? enPlace = null;
try
{
    string Ici(params string[] parties) => Path.Combine([refus, .. parties]);
    foreach (var d in new[] { "outils", "depot", "copie", @"scripts", @"temp\rigv3-verif-chat-banc", @"RigV3\serveur-dev-en-place", "autowin-hdesk" }) Directory.CreateDirectory(Ici(d));
    File.WriteAllText(Ici("outils", "dotnet.cmd"), "@echo dotnet %*>>\"%BANC_TRACE%\"\r\n@if \"%1\"==\"run\" exit /b %BANC_CODE%\r\n@exit /b 1\r\n");
    File.WriteAllText(Ici("RigV3", "donnees-dev.json"), "{\"commune\":\"banc_commune\",\"compte\":\"AGENT.DU.POSTE\",\"greffe\":\"9999\"}");
    const string AppelSql = "\nStart-SqlDev\n";
    var texteScript = File.ReadAllText(Path.Combine(racine, "donnees-dev.ps1")).ReplaceLineEndings("\n");
    Exiger(texteScript.Split(AppelSql).Length == 2, "donnees-dev.ps1 : un seul appel a Start-SqlDev, que le banc retire");
    File.WriteAllText(Ici("depot", "donnees-dev.ps1"), texteScript.Replace(AppelSql, "\n"));
    foreach (var (de, vers) in new[] { ("LanceursCheck.dll", "RigV3.Serveur.dll"), ("LanceursCheck.runtimeconfig.json", "RigV3.Serveur.runtimeconfig.json") })
        File.Copy(Path.Combine(AppContext.BaseDirectory, de), Ici("RigV3", "serveur-dev-en-place", vers));
    var ecoute = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    ecoute.Start(); var portEnPlace = ((System.Net.IPEndPoint)ecoute.LocalEndpoint).Port; ecoute.Stop();
    var demarrage9 = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
    foreach (var a in new[] { Ici("RigV3", "serveur-dev-en-place", "RigV3.Serveur.dll"), "--urls", $"http://127.0.0.1:{portEnPlace}" }) demarrage9.ArgumentList.Add(a);
    enPlace = Process.Start(demarrage9)!;
    async Task<string> Sante()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        for (var i = 0; i < 40; i++)
            try { return await http.GetStringAsync($"http://127.0.0.1:{portEnPlace}/sante"); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { await Task.Delay(250); }
        return "muet";
    }
    Exiger((await Sante()).Contains("banc_commune"), $"le serveur en place repond (pid {enPlace.Id}, port {portEnPlace})");
    var chemin9 = Ici("outils") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
    foreach (var (codeBases, codeAttendu, dit, quoi) in new[] {
        ("3", 1, "IMPORT REFUSE", "l'import est refuse"),
        ("1", 1, "ne sont pas pretes (code 1)", "les bases ne sont pas pretes, pour une autre raison"),
        ("0", 0, "agent AGENT.DU.POSTE", "jumeau accepte, les bases sont pretes : le script va au bout") })
    {
        var trace = Ici($"trace-{codeBases}.txt");
        var (code, sortie) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Ici("depot", "donnees-dev.ps1"), "-Port", $"{portEnPlace}"],
            TimeSpan.FromSeconds(120), new() { ["PATH"] = chemin9, ["LOCALAPPDATA"] = refus, ["BANC_CODE"] = codeBases, ["BANC_TRACE"] = trace, ["RIGV3_DONNEES_DEV"] = "" });
        var appels = File.Exists(trace) ? File.ReadAllText(trace) : "";
        var plat = string.Join(" ", sortie.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));   // PowerShell coupe un message a la largeur de sa console
        var pid = codeBases != "3" || plat.Replace(" ", "").Contains($"(pid{enPlace.Id})resteenservice");
        Exiger(code == codeAttendu && plat.Contains(dit) && pid && plat.Contains("IMPORT REFUSE") == (codeBases == "3") && appels.Contains("donnees-dev") && !appels.Contains("dotnet build")
               && !enPlace.HasExited && (await Sante()).Contains("banc_commune"),
            $"donnees-dev.ps1, {quoi} : code {code} (attendu {codeAttendu}), dit, aucun serveur construit, celui en place repond toujours -- « {plat[..Math.Min(plat.Length, 330)]} »");
    }

    // verifier-copie.ps1, une verification deja ouverte (son application, son serveur du port 5101) : un faux donnees-dev.ps1 et un faux bureau cache notent chaque geste.
    File.Copy(Path.Combine(racine, "verifier-copie.ps1"), Ici("copie", "verifier-copie.ps1"));
    File.WriteAllText(Ici("copie", "donnees-dev.ps1"), """
        param([switch]$Arreter, [int]$Port)
        Add-Content $env:BANC_TRACE $(if ($Arreter) { "arreter $Port" } elseif ($Port -eq 5101) { 'demarrer sur le port deja pris' } else { 'demarrer a cote' })
        if (-not $Arreter -and $env:BANC_CODE -eq '3') { throw 'IMPORT REFUSE : le faux' }
        """);
    File.WriteAllText(Ici("scripts", "hdesk-lancer.ps1"), "Add-Content $env:BANC_TRACE 'ouvrir'; exit 3");
    File.WriteAllText(Ici("scripts", "hdesk-fermer.ps1"), "Add-Content $env:BANC_TRACE 'fermer'; '{\"ferme\":true}'");
    var (note, seanceOuverte, ficheOuverte) = (Ici("temp", "rigv3-verif-chat-banc", "port.txt"), Ici("temp", "rigv3-verif-chat-banc", "seance.json"), Ici("autowin-hdesk", "chat-banc.json"));
    foreach (var (codeBases, attendu, dit, quoi) in new[] {
        ("3", "demarrer a cote", "IMPORT REFUSE", "import refuse : rien n'est referme, l'application et le serveur d'avant restent"),
        ("0", "demarrer a cote|fermer|arreter 5101", "ne compile pas", "jumeau accepte : le serveur neuf d'abord, l'ancienne verification refermee ensuite") })
    {
        File.WriteAllText(note, "5101\r\n"); File.WriteAllText(seanceOuverte, "{}"); File.WriteAllText(ficheOuverte, "{\"pid\":0}");
        var trace = Ici($"gestes-{codeBases}.txt");
        var (code, sortie) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Ici("copie", "verifier-copie.ps1"), "-Fil", "banc", "-Autowin", refus, "-Compte", "autre.agent"],
            TimeSpan.FromSeconds(60), new() { ["PATH"] = chemin9, ["LOCALAPPDATA"] = refus, ["TEMP"] = Ici("temp"), ["TMP"] = Ici("temp"), ["BANC_CODE"] = codeBases, ["BANC_TRACE"] = trace, ["RIGV3_DONNEES_DEV"] = "" });
        var gestes = File.Exists(trace) ? File.ReadAllLines(trace).Where(l => !l.StartsWith("dotnet ") && !System.Text.RegularExpressions.Regex.IsMatch(l, "^arreter (?!5101)")).ToList() : [];
        var portNote = File.Exists(note) ? File.ReadAllText(note).Trim() : "(aucun)";
        Exiger(code == 1 && sortie.Contains(dit) && string.Join("|", gestes) == attendu && File.Exists(seanceOuverte) && portNote.Split('\n').Length == 1 && portNote == "5101" == (codeBases == "3"),
            $"verifier-copie.ps1, {quoi} (code {code} ; gestes : {string.Join(" | ", gestes)} ; port note : {portNote})");
    }
}
finally
{
    if (enPlace is { HasExited: false }) { enPlace.Kill(); enPlace.WaitForExit(10_000); }
    try { Directory.Delete(refus, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
}

// Reconstruire D'ABORD dans un dossier neuf (la dll du serveur en cours est verrouillee), arreter l'ancien ENSUITE,
// demarrer le neuf enfin : la coupure ne dure que le demarrage.
var texteDonnees = File.ReadAllText(Path.Combine(racine, "donnees-dev.ps1"));
var debutRelance = texteDonnees.IndexOf("function Start-ServeurDev", StringComparison.Ordinal);
var relance = debutRelance < 0 ? "" : texteDonnees[debutRelance..texteDonnees.IndexOf("\n}", debutRelance, StringComparison.Ordinal)];
var (construction, arret, demarrage) = (relance.IndexOf("& dotnet build", StringComparison.Ordinal),
    relance.IndexOf("Stop-ServeurDev", StringComparison.Ordinal), relance.IndexOf("Start-HorsSession", StringComparison.Ordinal));
Exiger(construction > 0 && arret > construction && demarrage > arret,
    $"donnees-dev.ps1, Start-ServeurDev : construction dans un dossier neuf (caractere {construction}), PUIS arret de l'ancien ({arret}), PUIS demarrage ({demarrage})");
// Des donnees de dev, aucune feuille ne sort : les deux serveurs (celui du poste, celui partage) gardent l'imprimante simulee meme si le
// poste porte « Impression__Mode=Windows ».
string FonctionDonnees(string nom)
{
    var debut = texteDonnees.IndexOf("function " + nom, StringComparison.Ordinal);
    return debut < 0 ? "" : texteDonnees[debut..texteDonnees.IndexOf("\n}", debut, StringComparison.Ordinal)];
}
var partage = FonctionDonnees("Start-Partage");
Exiger(System.Text.RegularExpressions.Regex.IsMatch(FonctionDonnees("Get-EnvServeur"), @"(?m)^\s*'Impression__Mode'\s*=\s*'Simulee'")
       && relance.Contains("$env_serveur = Get-EnvServeur 'Development'") && partage.Contains("$variables = Get-EnvServeur "),
    "donnees-dev.ps1, Start-ServeurDev et Start-Partage : l'impression simulee est imposee aux deux serveurs");
// Ouvert au reseau (2026-12-29, conv-3289) : en Development, l'en-tete X-RigV3-Compte ferait de n'importe qui un administrateur.
Exiger(partage.Contains("Get-EnvServeur 'Production'") && partage.Contains("DomainAuthenticated") && !partage.Contains("0.0.0.0"),
    "donnees-dev.ps1, Start-Partage : en Production (session Windows exigee), sur la seule adresse du reseau du domaine");
// Jarvitel (2026-12-30, conv-3320) : sans la cle, les deux serveurs ferment les routes du relais et la barre repond « pas joignable » sans fin.
Exiger(FonctionDonnees("Get-EnvServeur").Contains("$variables['Jarvitel__CleRelais'] = $cleRelais") && partage.Contains("Test-CleRelais $partage $cleRelais")
       && FonctionDonnees("Start-RelaisJarvitel").Contains("RIGV3_SERVEURS_JUMEAUX = $jumeaux"),
    "donnees-dev.ps1 : la cle du relais Jarvitel va aux deux serveurs, et le relais connait celui des collegues");
// Une fenetre SQL en cours (fenetre-sql.ps1) eteint a la fin la base qu'elle a allumee, sauf si son repere a disparu : le partage
// le retire avant tout, meme deja ouvert, sinon les collegues perdent les donnees a la fin des essais d'un agent (2026-12-29).
Exiger(partage.IndexOf("Remove-Item (Join-Path $reglages 'sql-allumee.txt')", StringComparison.Ordinal) is > 0 and var retrait
       && retrait < partage.IndexOf("Donnees deja partagees", StringComparison.Ordinal),
    "donnees-dev.ps1, Start-Partage : reprend la base a une fenetre SQL en cours, qui ne l'eteindra plus");

// Une fenetre SQL attend que le poste ait de quoi la porter ; seule, seul le disque compte, et moitie moins. Le 02/01/2027, le disque de Docker
// est tombe a 0 trois fois, et avec lui tous les essais en cours (conv-3115). Le script entier est joue dans un dossier a lui avec un
// faux docker et un faux wsl, reserve posee (sur un disque de moins de 5 Go libres, il attend, et ce banc rougit) ; ses seuils le sont par la fonction seule.
var fenetre = Path.Combine(Path.GetTempPath(), "rigv3-banc-fenetre-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(Path.Combine(fenetre, "RigV3", "sql-places"));
try
{
    File.WriteAllText(Path.Combine(fenetre, "docker.cmd"), """
        @echo off
        if "%1"=="info" echo 6
        if not "%1"=="inspect" exit /b 0
        echo %* | findstr Health >nul && echo healthy || echo true
        """);
    // Ce que la machine de Docker repond, tel que lu le 02/01/2027.
    File.WriteAllText(Path.Combine(fenetre, "wsl.cmd"), """
        @echo off
        echo Filesystem           1024-blocks    Used Available Capacity Mounted on
        echo /dev/sdd             1055762868 939306428 111196984  89%% /mnt/docker-desktop-disk
        echo 782343072	/mnt/docker-desktop-disk/lest-disque-c
        """);
    Task<(int Code, string Sortie)> Fenetre() => LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
        Path.Combine(racine, "fenetre-sql.ps1"), "Write-Host JOUE"], TimeSpan.FromSeconds(120),
        new() { ["LOCALAPPDATA"] = fenetre, ["PATH"] = fenetre + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"), ["RIGV3_SQL_PLACES"] = "3" });
    var derniere = Path.Combine(fenetre, "RigV3", "sql-derniere.txt");
    File.WriteAllText(derniere, "");
    var seule = await Fenetre();
    Exiger(seule.Code == 0 && seule.Sortie.Contains("JOUE") && !seule.Sortie.Contains("en attente"),
        $"fenetre-sql.ps1, seule : ouvre tout de suite, meme juste apres une autre (code {seule.Code} « {Debut(seule.Sortie)} »)");
    Task<(int Code, string Sortie)> seconde;
    bool attendait;
    await using (new FileStream(Path.Combine(fenetre, "RigV3", "sql-places", "1"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
    {
        File.WriteAllText(derniere, "");
        seconde = Fenetre();
        attendait = await Task.WhenAny(seconde, Task.Delay(TimeSpan.FromSeconds(20))) != seconde;
    }
    var apres = await seconde;
    Exiger(attendait && apres.Code == 0 && apres.Sortie.Contains("Fenetre SQL en attente, 0 avant celle-ci : ") && apres.Sortie.Contains("JOUE"),
        $"fenetre-sql.ps1, une autre vient d'ouvrir : attend, le dit, puis joue quand elle est seule (code {apres.Code}, attendait {attendait} « {Debut(apres.Sortie)} »)");

    var harnaisFenetre = Path.Combine(fenetre, "harnais.ps1");
    File.WriteAllText(harnaisFenetre, """
        param([string]$Script, [string]$derniere)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -in 'Lire-Manque', 'Lire-DisqueDocker') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        function Get-CimInstance { param($Classe) [pscustomobject]@{ FreePhysicalMemory = $script:memoire * 1MB } }
        function Get-PSDrive { param($Nom) [pscustomobject]@{ Free = $script:disque * 1GB } }
        function wsl { $script:dedans }
        function Lire($cas, $seule, $m, $d, $age, $docker) {
            # Docker : rien s'il ne repond pas ; sans reserve, du ne trouve pas son dossier et n'ecrit rien.
            $script:dedans = if ($docker) { "/dev/sdd 1055762868 939306428 $([long]($docker[0] * 1MB)) 89% /mnt/docker-desktop-disk"; if ($docker[1]) { "782343072`t/mnt/docker-desktop-disk/lest-disque-c" } }
            $script:memoire = $m; $script:disque = $d; (Get-Item $derniere).LastWriteTime = (Get-Date).AddSeconds(-$age)
            "$cas=$(Lire-Manque $seule)"
        }
        Lire 'large' $false 2.5 20.5 61
        Lire 'memoire' $false 1.9 50 61
        Lire 'disque' $false 8 19.5 61
        Lire 'recente' $false 8 50 20
        Lire 'seule' $true 1.9 10.5 20
        Lire 'seule, disque' $true 8 9.5 61
        Lire 'sans reserve' $false 8 19.5 61 @(100, $false)
        Lire 'reserve' $false 8 8.5 61 @(20.5, $true)
        Lire 'reserve, docker' $false 8 50 61 @(19.5, $true)
        Lire 'reserve, windows' $false 8 7.5 61 @(100, $true)
        Lire 'reserve, seule' $true 1.9 5.5 20 @(10.5, $true)
        Lire 'reserve, seule, docker' $true 8 50 61 @(9.5, $true)
        Lire 'reserve, seule, windows' $true 8 4.5 61 @(100, $true)
        """);
    var (codeManque, luManque) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisFenetre,
        "-Script", Path.Combine(racine, "fenetre-sql.ps1"), "-derniere", derniere], TimeSpan.FromSeconds(60));
    var manques = luManque.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains('=')).Select(l => l.Split('=', 2)).ToLookup(x => x[0], x => x[1]);
    foreach (var (cas, attendu) in new[] { ("large", ""), ("memoire", "moins de 2 Go de memoire libre"), ("disque", "moins de 20 Go libres sur le disque de Docker"),
                 ("recente", "une autre vient d'ouvrir"), ("seule", ""), ("seule, disque", "moins de 10 Go libres sur le disque de Docker"),
                 ("sans reserve", "moins de 20 Go libres sur le disque de Docker"), ("reserve", ""), ("reserve, docker", "moins de 20 Go libres dans Docker"),
                 ("reserve, windows", "moins de 8 Go libres pour Windows"), ("reserve, seule", ""), ("reserve, seule, docker", "moins de 10 Go libres dans Docker"),
                 ("reserve, seule, windows", "moins de 5 Go libres pour Windows") })
        Exiger(manques[cas].FirstOrDefault() == attendu,
            $"fenetre-sql.ps1, ce qui manque au poste, cas « {cas} » : « {attendu} » (lu : « {manques[cas].FirstOrDefault() ?? $"rien, code {codeManque} : {Debut(luManque)}"} »)");
}
finally { Directory.Delete(fenetre, recursive: true); }

// Le serveur lance par ce script se reconnait a sa LIGNE DE COMMANDE. Reconnu a une note sur disque, il devenait « pas le notre »
// des que la note disparaissait : perime, jamais relance, et l'ecran appelait une adresse qu'il n'avait pas (404). Get-ServeurDev, lue
// dans donnees-dev.ps1, regarde de faux processus, sans aucune note ; les jumeaux, proches d'une lettre, ne sont pas les notres.
var processus = Path.Combine(Path.GetTempPath(), "rigv3-banc-serveur-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(processus);
try
{
    var harnaisServeur = Path.Combine(processus, "harnais.ps1");
    File.WriteAllText(harnaisServeur, """
        param([string]$Script, [string]$Reglages)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -eq 'Get-ServeurDev') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        $reglages = $Reglages; $adresse = 'http://127.0.0.1:5080'
        function Get-CimInstance { param($Classe, $Filter, $ErrorAction) $script:processus | Where-Object { $Filter -like "*'$($_.Name)'*" } }
        function Get-Process { param($Id, $ErrorAction) [pscustomobject]@{ Id = $Id } }
        function Lire($nom, $ligne, $programme = 'dotnet.exe') {
            $script:processus = @([pscustomobject]@{ ProcessId = 1; Name = 'dotnet.exe'; CommandLine = $null },   # un dotnet d'une autre session : ligne illisible
                                  [pscustomobject]@{ ProcessId = 7; Name = $programme; CommandLine = $ligne })
            "$nom=$((Get-ServeurDev).Id)"
        }
        $dll = "$reglages\serveur-dev-20261216-192540\RigV3.Serveur.dll"
        Lire 'notre' "dotnet  `"$dll`" --urls $adresse "
        Lire 'port' "dotnet  `"$dll`" --urls http://127.0.0.1:5099 "
        Lire 'portlong' "dotnet  `"$dll`" --urls http://127.0.0.1:50801 "
        Lire 'depot' "dotnet  `"C:\depot\Serveur\bin\RigV3.Serveur.dll`" --urls $adresse "
        Lire 'lot' "dotnet  `"$reglages\serveur-lot4\RigV3.Serveur.dll`" --urls $adresse "
        Lire 'cmd' "cmd.exe /c `"dotnet `"$dll`" --urls $adresse`"" 'cmd.exe'
        """);
    var (codeServeur, lu) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisServeur,
        "-Script", Path.Combine(racine, "donnees-dev.ps1"), "-Reglages", processus], TimeSpan.FromSeconds(60));
    var reconnus = lu.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains('=')).Select(l => l.Split('=', 2)).ToLookup(x => x[0], x => x[1]);
    foreach (var (cas, attendu, quoi) in new[] {
        ("notre", "7", "le serveur lance par ce script, sans aucune note sur disque : reconnu, donc relance quand il est perime"),
        ("port", "", "le meme programme sur un autre port : pas celui-ci"),
        ("portlong", "", "un port qui commence pareil (50801) : pas celui-ci"),
        ("depot", "", "un serveur lance a la main depuis le depot : jamais arrete"),
        ("lot", "", "un serveur d'essai range a cote (serveur-lot4) : jamais arrete"),
        ("cmd", "", "le cmd qui tient le journal : ce n'est pas le serveur") })
        Exiger(reconnus[cas].FirstOrDefault() == attendu, $"donnees-dev.ps1, Get-ServeurDev, {quoi} (lu : « {reconnus[cas].FirstOrDefault() ?? $"rien, code {codeServeur} : {lu.Split('\n')[0]}"} »)");
}
finally { Directory.Delete(processus, recursive: true); }

// 6. dev.ps1 reconnait SON application (2026-12-16, conv-2628). Le carnet (RigV3Desktop.exe --jarvitel, enfant de
// l'application) et l'instance d'un agent ont le meme exe. Reconnus a leur chemin, ils passaient pour elle : fenetre
// principale fermee, carnet ouvert, dev.ps1 ne voyait rien et la fenetre ne revenait jamais. Le banc lit les fonctions DANS
// dev.ps1 et leur montre un faux arbre de processus, le meme que le vrai : watch -> dotnet-watch -> « dotnet run » -> application -> carnet.
var faux = Path.Combine(Path.GetTempPath(), "rigv3-banc-arbre-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(faux);
try
{
    var harnaisArbre = Path.Combine(faux, "harnais.ps1");
    File.WriteAllText(harnaisArbre, """
        param([string]$Script)
        $arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$null)
        foreach ($f in $arbre.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
            if ($f.Name -in 'Get-AppRig', 'Test-WatchTravaille') { . ([scriptblock]::Create($f.Extent.Text)) }
        }
        $exe = 'C:\depot\bin\RigV3Desktop.exe'
        function Proc($id, $parent, $nom, $chemin, $options = '') {
            [pscustomobject]@{ ProcessId = $id; ParentProcessId = $parent; Name = $nom; ExecutablePath = $chemin; CommandLine = "$chemin $options"; Id = $id; Path = $chemin }
        }
        function Get-CimInstance { param($Classe, $Filter, $ErrorAction) $script:processus | Where-Object { $Filter -like "*'$($_.Name)'*" } }
        function Get-Process { param($Id, $Name, $ErrorAction) $script:processus | Where-Object { if ($Id) { $_.ProcessId -eq $Id } else { $_.Name -eq "$Name.exe" } } }
        $dotnet = 'C:\dotnet\dotnet.exe'
        $watch = (Proc 10 1 'dotnet.exe' $dotnet), (Proc 11 10 'dotnet.exe' $dotnet)
        $run = Proc 12 11 'dotnet.exe' $dotnet
        $app = Proc 90 12 'RigV3Desktop.exe' $exe
        $carnet = Proc 20 90 'RigV3Desktop.exe' $exe '--jarvitel'      # pid plus petit : Get-Process le rendait en premier
        $agent = Proc 21 5 'RigV3Desktop.exe' $exe
        $autreWatch = (Proc 30 1 'dotnet.exe' $dotnet), (Proc 31 30 'RigV3Desktop.exe' $exe)
        function Lire($nom, $liste) {
            $script:processus = @($liste | ForEach-Object { $_ })
            "$nom=$(@(Get-AppRig 10 | ForEach-Object { $_.Id }) -join ',') $([bool](Get-Command Test-WatchTravaille -ErrorAction SilentlyContinue) -and (Test-WatchTravaille 10))"
        }
        Lire 'ouverte' @($watch, $run, $app, $carnet, $agent, $autreWatch)
        Lire 'fermee' @($watch, $carnet, $agent, $autreWatch)
        Lire 'compilation' @($watch, $run, $carnet)
        """);
    var (codeArbre, lu) = await LancerAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harnaisArbre,
        "-Script", Path.Combine(racine, "dev.ps1")], TimeSpan.FromSeconds(60));
    var arbres = lu.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains('=')).Select(l => l.Split('=', 2)).ToDictionary(x => x[0], x => x[1]);
    foreach (var (cas, attendu, quoi) in new[] {
        ("ouverte", "90 True", "application, carnet et instance d'un agent ouverts : l'application est celle que watch a lancee"),
        ("fermee", " False", "application fermee, carnet et instance d'un agent encore ouverts : plus d'application, watch au repos"),
        ("compilation", " True", "application fermee, watch compile ou relance : pas d'application, watch travaille") })
        Exiger(arbres.GetValueOrDefault(cas) == attendu, $"dev.ps1, {quoi} (lu : « {arbres.GetValueOrDefault(cas, $"rien, code {codeArbre} : {lu.Split('\n')[0]}")} »)");
}
finally { Directory.Delete(faux, recursive: true); }

// 7. Un commit ne redemarre pas l'application ouverte (2026-12-16, conv-2628). L'empreinte du commit ecrite dans l'AssemblyInfo genere
// changeait apres chaque commit : dotnet watch y lisait un « redemarrage requis » (ENC0003) a la compilation suivante. Absente en
// Debug des deux projets que watch suit ; gardee en livraison, et par le serveur, dont donnees-dev.ps1 lit le commit.
foreach (var (projet, configuration, attendu) in new[] {
    ("RigV3Desktop.csproj", "Debug", "false"), ("Contrats/RigV3.Contrats.csproj", "Debug", "false"),
    ("RigV3Desktop.csproj", "Release", "true"), ("Serveur/RigV3.Serveur.csproj", "Debug", "true") })
{
    var (_, valeur) = await LancerAsync("dotnet", ["msbuild", Path.Combine(racine, projet), $"-p:Configuration={configuration}",
        "-getProperty:IncludeSourceRevisionInInformationalVersion"], TimeSpan.FromSeconds(60));
    Exiger(valeur == attendu, $"{projet} en {configuration} : commit dans la version = {attendu} (lu : {valeur})");
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "LanceursCheck : VERT" : $"LanceursCheck : {echecs.Count} ECHEC(S)");
return echecs.Count == 0 ? 0 : 1;

// La sante du serveur en place, comme le vrai la rend, a toute requete ; sa version sans commit le fait reprendre tel quel.
static async Task<int> FauxServeurAsync(Uri adresse)
{
    var ecoute = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, adresse.Port);
    ecoute.Start();
    const string Corps = "{\"etat\":\"ok\",\"base\":\"banc_commune\",\"version\":\"2026.1.0\"}";
    while (true)
    {
        using var client = await ecoute.AcceptTcpClientAsync();
        try
        {
            var flux = client.GetStream();
            await flux.ReadAsync(new byte[4096]);
            await flux.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Corps.Length}\r\nConnection: close\r\n\r\n{Corps}"));
        }
        catch (IOException) { }
    }
}

static async Task<(int Code, string Sortie)> LancerAsync(string exe, string[] arguments, TimeSpan delai, Dictionary<string, string>? env = null)
{
    var d = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    foreach (var a in arguments) d.ArgumentList.Add(a);
    foreach (var (k, v) in env ?? []) d.Environment[k] = v;
    using var p = Process.Start(d)!;
    var (sortie, erreur) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
    using var fin = new CancellationTokenSource(delai);
    try { await p.WaitForExitAsync(fin.Token); }
    catch (OperationCanceledException) { p.Kill(entireProcessTree: true); return (-1, $"delai de {delai.TotalSeconds} s depasse"); }
    return (p.ExitCode, (await sortie + await erreur).Trim());
}

// Un Job Windows, comme celui d'une session d'agent Autowin : le terminer tue tous les processus qu'il contient.
static class Job
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObject(IntPtr attributs, string? nom);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processus);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    public static IntPtr Creer() => CreateJobObject(IntPtr.Zero, null);
    public static bool Ajouter(IntPtr job, Process p) => AssignProcessToJobObject(job, p.Handle);
    public static void Terminer(IntPtr job) { TerminateJobObject(job, 1); CloseHandle(job); }
}
