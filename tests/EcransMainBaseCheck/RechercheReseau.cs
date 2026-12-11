using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

// Banc de la RECHERCHE SUR LE RESEAU de l'ecran « Parametres » (demande du 10/12/2026 : l'option B -- parcourir les plages d'adresses
// du greffe --, « plus bouton pour lancer un scan des scanners et imprimantes »), joue a la fin de Program.cs, SANS base :
//   A. les plages (LirePlage, LirePlages, Adresses, PlagesProposees), chacune avec son refus ;
//   B. la reconnaissance (Reconnaitre, TitreDe, EsclDe) : scanner, imprimante, multifonction, autre ;
//   C. SNMP v1 (RequeteSnmp octet par octet, ReponseSnmp : la description, puis les reponses refusees) ;
//   D. les quatre etapes (EtapesScanner, EtapesImprimante, Decrire, FileVers) ;
//   E. les sources des pilotes TWAIN (LireSourcesPilotes) sur un dossier jetable ;
//   F. le parcours (EcranParametres.Recherche) avec une sonde simulee : les trouves, les ecartes, l'ajout a la main ;
//   G. une VRAIE sonde sur 127.0.0.1 : un faux scanner (page web « Canon DR-S150 », eSCL) ecoute sur un port libre ; un port
//      ferme n'est pas vu ;
//   H. « Installer le pilote » : le choix du pilote, le nom de la file, le VRAI script joue par PowerShell en -WhatIf (sans droits,
//      rien ne change), les refus de Windows, puis le geste de l'ecran (PILOTE au vert une fois la file relue).
//   I. (10/12/2026, « pareil pour les scanners ») un SCANNER : la famille de pilote Canon (DR-S1xx, DR-S2xx/3xx, aucun autre), les
//      gestes de ses etapes (installer, declarer, ni l'un ni l'autre), l'installation SANS assistant (l'installateur silencieux de
//      la famille, modele et serie lus par eSCL, le .ini du service Canon, le VRAI script joue par PowerShell sur des dossiers
//      jetables) et ce que l'ecran en dit (faite, refusee, trop longue, absente) ; les noms des sources TWAIN (Analyser, NomPour, et le VRAI script lu par le
//      PowerShell 32 bits de ce poste : il ouvre et referme le gestionnaire TWAIN) ; puis « Déclarer à RIG » (DeclarerScannerAsync).

/// <summary>Le banc de la recherche sur le reseau (<paramref name="Verifier"/> : l'Exiger de Program.cs).</summary>
internal sealed record BancRechercheReseau(Action<bool, string> Verifier)
{
    private void Exiger(bool ok, string quoi) => Verifier(ok, quoi);

    public async Task JouerAsync()
    {
        Plages();
        Reconnaissance();
        Snmp();
        Etapes();
        Pilotes();
        await ParcoursAsync();
        await VraieSondeAsync();
        await InstallationAsync();
        await ScannerAsync();
    }

    // ---- I. Un scanner : installer son pilote Canon, le declarer a RIG
    private async Task ScannerAsync()
    {
        Exiger(InstallationScanner.Famille("DR-S150 JU410922:172.20.6.218") == InstallationScanner.FamilleDrS100
               && InstallationScanner.Famille(null, "imageFORMULA DR S130") == InstallationScanner.FamilleDrS100
               && InstallationScanner.Famille("DR-S350NW KK0401326:172.20.64.22") == InstallationScanner.FamilleDrS300
               && InstallationScanner.Famille("Canon DR-S250N") == InstallationScanner.FamilleDrS300,
            "scanner : DR-S130/150 -> l'installation DR-S100Series ; DR-S250N/350NW -> DR-S300Series (le nom au greffe, ou le modele lu sur le reseau)");
        Exiger(InstallationScanner.Famille("Xerox WIA - Xerox AltaLink C8130") is null && InstallationScanner.Famille("Canon DR-C230") is null
               && InstallationScanner.Famille("DR-S1500 X") is null && InstallationScanner.Famille(null, "") is null,
            "scanner : un Xerox, un Canon DR-C, un numero plus long ou rien -> aucune installation (jumeaux)");

        // Les gestes. Un Canon du greffe qui repond sans source du pilote : « Installer le pilote », son conseil ; desactive, « Activer » a cote.
        string Etats(EtapeAppareil[] e) => string.Join(",", e.Select(x => $"{x.Nom}:{x.Etat}"));
        var canon = new ScannerGreffeLu("DR-S150 JU410922:172.20.6.218", "DR-S150 JU410922:172.20.6.218", false);
        var (e1, s1, g1) = EcranParametres.EtapesScanner("172.20.6.218", true, null, canon, AvecSource, peutActiver: true);
        Exiger(Etats(e1) == "Réseau:ok,Pilote:ko,Déclaré:ok,Activé:ko" && s1 == EcranParametres.ConseilInstallerScanner("172.20.6.218")
               && g1.SequenceEqual([EcranParametres.GesteInstaller, EcranParametres.GesteActiver]),
            $"scanner : un Canon DR-S du greffe sans source du pilote -> « Installer le pilote » et son conseil, puis Activer ({s1} ; {string.Join(",", g1)})");
        var (_, _, g2) = EcranParametres.EtapesScanner("172.20.6.218", false, null, canon, AvecSource, peutActiver: false);
        var xerox = new ScannerGreffeLu("Xerox Banc:10.0.0.7", "Xerox", true);
        var (_, s3, g3) = EcranParametres.EtapesScanner("10.0.0.7", true, null, xerox, AvecSource, peutActiver: true);
        Exiger(g2.SequenceEqual([EcranParametres.GesteTester]) && g3.Length == 0 && s3 == EcranParametres.ConseilPilote("10.0.0.7"),
            $"scanner : muet -> Tester seul ; un Xerox sans source -> le conseil d'avant, pas de bouton (jumeaux) ({string.Join(",", g2)} ; {s3})");
        var (_, s4, g4) = EcranParametres.EtapesScanner("10.0.0.9", true, null, null, AvecSource, peutActiver: true, modele: "Canon DR-S350NW");
        Exiger(g4.SequenceEqual([EcranParametres.GesteInstaller]) && s4 == EcranParametres.ConseilInstallerScanner("10.0.0.9"),
            $"scanner : trouve sur le reseau, son modele lu (DR-S350NW), sans source -> « Installer le pilote » ({string.Join(",", g4)})");
        var (e5, s5, g5) = EcranParametres.EtapesScanner("10.0.0.1", true, null, null, AvecSource, peutActiver: true);
        var (_, s6, g6) = EcranParametres.EtapesScanner("10.0.0.1", true, null, null, AvecSource, peutActiver: false);
        Exiger(Etats(e5) == "Réseau:ok,Pilote:ok,Déclaré:ko,Activé:ko" && g5.SequenceEqual([EcranParametres.GesteDeclarer])
               && s5 == EcranParametres.ConseilDeclarerScanner && g6.Length == 0 && s6 == EcranParametres.ConseilDeclarer,
            $"scanner : trouve, la source de son pilote la, absent du greffe -> « Déclarer à RIG » (agent d'Amitel) ; agent du greffe -> le conseil d'avant, aucun bouton ({string.Join(",", g5)} / {string.Join(",", g6)})");

        // L'installation SANS assistant (conv-2467 : « c mieu de passer par CLI sans faire chier le user ») : l'installateur silencieux
        // de la famille, le modele et la serie du scanner, son fichier .ini, puis le VRAI script joue par PowerShell sur des dossiers jetables.
        var t = DateTime.UtcNow;
        var setups = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"\\srv\p\DR-S100Series_Driver_1.1.SP4\x64\bin\setup.exe", @"\\srv\p\DR-S100Series_Driver_1.1.SP4\x64\setup.exe",
            @"\\srv\p\DR-S100Series_Driver_1.1.SP3\x64\setup.exe", @"\\srv\p\DR-S300Series_Driver_1.0\x64\setup.exe",
        };
        (string, DateTime)[] paquets = [(@"\\srv\p\DR-S100Series_Driver_1.1.SP3", t.AddDays(-9)), (@"\\srv\p\DR-S100Series_Driver_1.1.SP4", t),
                                        (@"\\srv\p\DR-S300Series_Driver_1.0", t.AddDays(1)), (@"\\srv\p\Autre", t.AddDays(2))];
        Exiger(InstallationScanner.Installateur(InstallationScanner.FamilleDrS100, paquets, setups.Contains) == @"\\srv\p\DR-S100Series_Driver_1.1.SP4\x64\bin\setup.exe"
               && InstallationScanner.Installateur(InstallationScanner.FamilleDrS300, paquets, setups.Contains) == @"\\srv\p\DR-S300Series_Driver_1.0\x64\setup.exe"
               && InstallationScanner.Installateur(InstallationScanner.FamilleDrS100, paquets, f => setups.Contains(f) && !f.Contains(@"\bin\", StringComparison.Ordinal)) == @"\\srv\p\DR-S100Series_Driver_1.1.SP4\x64\setup.exe"
               && InstallationScanner.Installateur(InstallationScanner.FamilleDrS300, paquets.Take(2), setups.Contains) is null,
            "installation : le setup.exe d'InstallShield du paquet le plus recent de la famille (x64\\bin pour le DR-S100, x64 sinon) ; aucun paquet -> rien (jumeau)");
        Exiger(InstallationScanner.Modele("CANON DR-S350NW") == "DR-S350NW" && InstallationScanner.Modele(null, "imageFORMULA DR S150") == "DR-S150"
               && InstallationScanner.Modele("DR-S150 JU410922:172.20.6.218") == "DR-S150" && InstallationScanner.Modele("dr-s250n") == "DR-S250N"
               && InstallationScanner.Modele("Xerox AltaLink") is null
               && InstallationScanner.SerieDuNom("DR-S150 JU410922:172.20.6.218") == "JU410922" && InstallationScanner.SerieDuNom("Canon DR-S350NW") is null,
            "scanner : le modele ecrit comme Canon ; la serie lue dans le nom que le pilote donne a sa source, aucune sans (jumeau)");
        const string Escl = "<?xml version='1.0' encoding='UTF-8'?><scan:ScannerCapabilities xmlns:pwg='http://www.pwg.org/schemas/2010/12/sm'>"
                            + "<pwg:Version>2.9</pwg:Version><pwg:MakeAndModel>CANON DR-S350NW</pwg:MakeAndModel><pwg:Manufacturer>Canon</pwg:Manufacturer>"
                            + "<pwg:SerialNumber>KK0401298</pwg:SerialNumber><scan:UUID>5f3829f9-77d7-4192-9e96-b5ddfadf3611</scan:UUID></scan:ScannerCapabilities>";
        Exiger(InstallationScanner.LireEscl(Escl) == ("DR-S350NW", "KK0401298") && InstallationScanner.LireEscl("<html></html>") == (null, null),
            "scanner : modele et serie lus dans ses capacites eSCL (celles de 172.20.64.28, 10/12/2026) ; une page sans -> rien (jumeau)");
        var ini = InstallationScanner.Ini("DR-S150", "JU410922", "172.20.6.218");
        Exiger(ini == "[NetworkDriver]\r\nProductName=CANON DR-S150\r\nIPAddress=172.20.6.218\r\nSerialNumber=JU410922\r\nDeviceName=\r\nMacAddress=\r\n"
                      + "ConnectionType=3\r\nProductNameNoCanon=DR-S150\r\nProductNameNoHyphen=DRS150\r\nIPVersion=IPv4\r\nAutoDelete=0\r\n",
            "scanner : le fichier .ini au format de celui du service Canon de rigappdevmoteur (172.20.6.218.ini), garde (AutoDelete=0)");

        var dossier = Path.Combine(Path.GetTempPath(), $"rigv3-banc-canon-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dossier);
        try
        {
            // Le VRAI script, joue par PowerShell sans droits : un faux setup (.cmd) note ses arguments et fait ce que le pilote ferait.
            static async Task<int> PowerShell(string script, CancellationToken ct)
            {
                var info = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
                { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using var p = System.Diagnostics.Process.Start(info)!;
                await p.StandardOutput.ReadToEndAsync(ct);
                await p.WaitForExitAsync(ct);
                return p.ExitCode;
            }
            var arguments = Path.Combine(dossier, "arguments.txt");
            string FauxSetup(string nom, string twain, bool source, int code)
            {
                var chemin = Path.Combine(dossier, nom);
                File.WriteAllText(chemin, $"@echo %*> \"{arguments}\"\r\n@type nul > \"{Path.Combine(twain, "DRS100.ds")}\"\r\n"
                                          + (source ? $"@type nul > \"{Path.Combine(twain, "DRS100.10.0.0.1.ds")}\"\r\n" : "") + $"@exit /b {code}\r\n");
                return chemin;
            }
            async Task<(int Code, string Erreur)> Jouer(string setup, string twain, int attente = 5)
            {
                var sortie = Path.Combine(dossier, "sortie.txt");
                File.Delete(sortie);
                var code = await PowerShell(InstallationScanner.Script(setup, "DRS100", "10.0.0.1", ini, sortie, twain, Path.Combine(dossier, "reseau"),
                                                                       service: "", attente: attente), CancellationToken.None);
                return (code, File.Exists(sortie) ? File.ReadAllText(sortie).Trim() : "");
            }
            var twain1 = Directory.CreateDirectory(Path.Combine(dossier, "twain1")).FullName;
            var (c1, e1i) = await Jouer(FauxSetup("pilote.cmd", twain1, source: true, 0), twain1);
            var argsLus = File.Exists(arguments) ? File.ReadAllText(arguments).Trim() : "(non lance)";
            var iniEcrit = File.ReadAllText(Path.Combine(dossier, "reseau", "10.0.0.1.ini"));
            Exiger(c1 == 0 && argsLus == "/S /v\"/qn /norestart\"" && iniEcrit == ini,
                $"script, vrai PowerShell : pilote absent -> l'installateur en silencieux (/S /v\"/qn /norestart\"), le .ini ecrit tel quel, la source vue -> code 0 ({c1} ; {argsLus} ; {e1i})");
            File.Delete(arguments);
            var (c2, _) = await Jouer(FauxSetup("pilote.cmd", twain1, source: true, 0), twain1);
            Exiger(c2 == 0 && !File.Exists(arguments), $"script : pilote deja la -> l'installateur n'est pas relance (jumeau) ({c2})");
            var twain3 = Directory.CreateDirectory(Path.Combine(dossier, "twain3")).FullName;
            var (c3, e3) = await Jouer(FauxSetup("echec.cmd", twain3, source: false, 1603), twain3);
            var twain4 = Directory.CreateDirectory(Path.Combine(dossier, "twain4")).FullName;
            var (c4, e4) = await Jouer(FauxSetup("sanssource.cmd", twain4, source: false, 0), twain4, attente: 1);
            Exiger(c3 == 1 && e3 == "l'installateur de Canon a rendu le code 1603."
                   && c4 == 1 && e4 == "le pilote est installé, mais son service n'a pas créé la source de 10.0.0.1 en 1 s.",
                $"script : l'installateur echoue -> son code ; la source ne vient pas -> le dit, au bout de l'attente ({e3} / {e4})");

            // Le service Canon met de cote le .ini d'un scanner qu'il ne joint pas : il le renomme « <adresse>.ini.offline » (mesure le
            // 11/12/2026 sur le poste d'Amitel, DR-S150 eteint, juste apres l'installation de son pilote). Le script le dit aussitot, et
            // retire un .offline reste d'un essai precedent avant d'ecrire le .ini (sinon il le prendrait pour une mise de cote neuve).
            var reseauBanc = Path.Combine(dossier, "reseau");
            var iniBanc = Path.Combine(reseauBanc, "10.0.0.1.ini");
            File.WriteAllText(iniBanc + ".offline", "essai precedent");
            var twain5 = Directory.CreateDirectory(Path.Combine(dossier, "twain5")).FullName;
            var (c5, e5o) = await Jouer(FauxSetup("pilote5.cmd", twain5, source: true, 0), twain5);
            Exiger(c5 == 0 && !File.Exists(iniBanc + ".offline") && File.Exists(iniBanc),
                $"script : un .offline d'un essai precedent -> retire, le .ini ecrit, la source vue -> code 0 ({c5} ; {e5o})");
            File.Delete(iniBanc);
            using var finService = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var fauxService = Task.Run(async () =>
            {
                while (!finService.IsCancellationRequested)
                {
                    if (File.Exists(iniBanc)) { await Task.Delay(100); File.Move(iniBanc, iniBanc + ".offline", overwrite: true); return true; }
                    await Task.Delay(50);
                }
                return false;
            });
            var twain6 = Directory.CreateDirectory(Path.Combine(dossier, "twain6")).FullName;
            var (c6, e6o) = await Jouer(FauxSetup("pilote6.cmd", twain6, source: false, 0), twain6, attente: 20);
            Exiger(await fauxService && c6 == 1
                   && e6o == "le service du pilote Canon n'a pas joint le scanner 10.0.0.1 et l'a mis de côté : vérifiez qu'il est allumé, puis recliquez « Installer le pilote ».",
                $"script : le service met le .ini de cote (.offline) -> le dit aussitot, pas au bout de l'attente ({c6} ; {e6o})");

            // Ce que l'ecran dit de chaque issue, le lanceur simule : le script recu, le modele et la serie qu'il porte.
            var scripts = new List<string>();
            InstallationImprimante.Lanceur lancer(int code, string? erreur = null) => (script, _) =>
            {
                scripts.Add(script);
                if (erreur is not null) File.WriteAllText(System.Text.RegularExpressions.Regex.Match(script, @"\$sortie = '([^']+)'").Groups[1].Value, erreur);
                return Task.FromResult(code);
            };
            InstallationScanner.Identite identite = (a, _) => Task.FromResult<(string?, string?)>(a == "10.0.0.9" ? ("DR-S350NW", "KK0401298") : (null, null));
            var autre = await InstallationScanner.InstallerAsync("Xerox WIA - Xerox AltaLink C8130", "10.0.0.7", dossier, lancer(0), identite);
            var piegee = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1'; calc; '", dossier, lancer(0), identite);
            var injoignable = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1", Path.Combine(dossier, "absent"), lancer(0), identite);
            var vide = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1", dossier, lancer(0), identite);
            Exiger(autre is { Installe: false, Motif: not null } && piegee.Motif == "« 10.0.0.1'; calc; ' » n'est pas une adresse IPv4 : le pilote Canon enregistre un scanner par son adresse."
                   && injoignable.Motif!.StartsWith($"Les installations des pilotes Canon ({Path.Combine(dossier, "absent")}) ne s'ouvrent pas", StringComparison.Ordinal)
                   && vide.Motif == $"Aucune installation {InstallationScanner.FamilleDrS100} décompressée dans {dossier}." && scripts.Count == 0,
                $"installation : pas un Canon DR-S, adresse piegee, dossier injoignable, aucun paquet -> rien n'est lance, le motif ({piegee.Motif})");
            var s100 = Path.Combine(dossier, "DR-S100Series_Driver_1.1.SP4", "x64", "bin", "setup.exe");
            var s300 = Path.Combine(dossier, "DR-S300Series_Driver_1.0", "x64", "setup.exe");
            foreach (var f in new[] { s100, s300 }) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, ""); }
            var faite = await InstallationScanner.InstallerAsync("DR-S150 JU410922:172.20.6.218", "172.20.6.218", dossier, lancer(0), identite);
            var faite350 = await InstallationScanner.InstallerAsync("Canon DR-S350NW", "10.0.0.9", dossier, lancer(0), identite);
            Exiger(faite == new ScannerInstalle(true, "Pilote Canon installé, sans assistant : le scanner 172.20.6.218 est enregistré sur ce poste.")
                   && faite350.Installe && scripts.Count == 2
                   && scripts[0].Contains(InstallationImprimante.Litteral(s100), StringComparison.Ordinal)
                   && scripts[0].Contains("'DRS100.172.20.6.218.ds'", StringComparison.Ordinal)
                   && scripts[0].Contains(InstallationImprimante.Litteral(InstallationScanner.Ini("DR-S150", "JU410922", "172.20.6.218")), StringComparison.Ordinal)
                   && scripts[1].Contains(InstallationImprimante.Litteral(s300), StringComparison.Ordinal)
                   && scripts[1].Contains("'DRS300.10.0.0.9.ds'", StringComparison.Ordinal)
                   && scripts[1].Contains(InstallationImprimante.Litteral(InstallationScanner.Ini("DR-S350NW", "KK0401298", "10.0.0.9")), StringComparison.Ordinal),
                "installation : le setup de SA famille, la source attendue a son nom, le .ini avec le modele et la serie (lus par eSCL, sinon dans le nom au greffe)");
            var refusee = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1", dossier, lancer(InstallationImprimante.Annulee), identite);
            var longue = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1", dossier, lancer(InstallationImprimante.Depassee), identite);
            var echouee = await InstallationScanner.InstallerAsync("DR-S150 X:10.0.0.1", "10.0.0.1", dossier, lancer(1, "l'installateur de Canon a rendu le code 1603."), identite);
            Exiger(refusee is { Installe: false } && refusee.Motif!.StartsWith("Installation annulée", StringComparison.Ordinal)
                   && longue.Motif == "L'installation Canon n'a pas fini en 10 minutes : relisez la liste dans un moment."
                   && echouee.Motif == "L'installation Canon n'a pas abouti : l'installateur de Canon a rendu le code 1603.",
                $"installation : accord refuse, trop longue, echec du script -> le motif ({echouee.Motif})");
        }
        finally { Directory.Delete(dossier, true); }

        // Les noms des sources TWAIN : la sortie du script, puis le VRAI script lu par le PowerShell 32 bits de ce poste.
        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        var lues = SourcesTwain.Analyser($"SOURCE:{B64("DR-S150 JU410922:172.20.6.218")}\r\nbruit\nSOURCE:{B64("WIA-HP Scan é")}\nSOURCE:{B64("DR-S150 JU410922:172.20.6.218")}\n", 0);
        var enEchec = SourcesTwain.Analyser($"ECHEC:{B64("DLL introuvable")}\n", 1);
        Exiger(lues is { Echec: null } && lues.Noms.SequenceEqual(["DR-S150 JU410922:172.20.6.218", "WIA-HP Scan é"])
               && enEchec is { Noms: [], Echec: "les pilotes TWAIN de ce poste ne se lisent pas : DLL introuvable" }
               && SourcesTwain.Analyser("", 3).Echec == "les pilotes TWAIN de ce poste ne se lisent pas (code 3).",
            $"sources TWAIN : les noms (accents gardes, sans doublon ni bruit) ; l'echec du script, sinon son code ({enEchec.Echec})");
        Exiger(SourcesTwain.NomPour("172.20.6.218", lues.Noms) == "DR-S150 JU410922:172.20.6.218" && SourcesTwain.NomPour("172.20.6.21", lues.Noms) is null,
            "sources TWAIN : le nom qui porte l'adresse ; une adresse prefixe d'une autre ne la prend pas (jumeau)");
        var poste = await SourcesTwain.LireAsync(CancellationToken.None);
        Exiger(poste.Echec is null,
            $"sources TWAIN, vrai script : le PowerShell 32 bits ouvre et referme le gestionnaire TWAIN de ce poste ({poste.Echec ?? $"{poste.Noms.Length} source(s)"})");

        // « Déclarer à RIG » un scanner trouve : le nom que son pilote donne, envoye ; le contexte relu le montre declare, « Activer » ensuite.
        var avecSource = new SourcesPilotes(true, new HashSet<string> { "172.20.5.40" });
        var contexte = new ContexteParc([], [], [], [], avecSource, true);
        var recherche = new EcranParametres.Recherche("", 0, contexte);
        recherche.Ajouter(new("172.20.5.40", true, [80], TitreWeb: "Canon DR-S150"));
        recherche.Terminer();
        Exiger(recherche.Vue().Appareils.Single() is { Sorte: RechercheReseau.Scanner } a && a.Gestes.SequenceEqual([EcranParametres.GesteDeclarer]),
            "declarer un scanner : trouve, la source de son pilote la, agent d'Amitel -> « Déclarer à RIG »");
        var envoyes = new List<string>();
        Task<ScannerDeclare> Declarer(string nom) { envoyes.Add(nom); return Task.FromResult(new ScannerDeclare(true, null)); }
        var illisible = await EcranParametres.DeclarerScannerAsync(recherche, "172.20.5.40", () => Task.FromResult(new LectureSourcesTwain([], "panne du banc")),
                                                                    Declarer, () => throw new InvalidOperationException("jamais"));
        var sansNom = await EcranParametres.DeclarerScannerAsync(recherche, "172.20.5.40", () => Task.FromResult(new LectureSourcesTwain(["DR-S150 AUTRE:172.20.5.41"], null)),
                                                                 Declarer, () => throw new InvalidOperationException("jamais"));
        var absente = await EcranParametres.DeclarerScannerAsync(recherche, "10.9.9.9", () => throw new InvalidOperationException("jamais"), Declarer, () => Task.FromResult(contexte));
        Exiger(illisible.Echec == "Le nom que son pilote lui donne ne se lit pas : panne du banc"
               && sansNom.Echec == "Aucun pilote de ce poste ne nomme un scanner à 172.20.5.40 : installez son pilote d'abord."
               && absente.Echec == "10.9.9.9 n'est plus dans la liste : testez-la à nouveau." && envoyes.Count == 0,
            $"declarer un scanner : noms illisibles, aucun a son adresse, adresse absente -> rien d'envoye, le motif ({sansNom.Echec})");
        var refus = await EcranParametres.DeclarerScannerAsync(recherche, "172.20.5.40", () => Task.FromResult(new LectureSourcesTwain(["DR-S150 JU499999:172.20.5.40"], null)),
                                                               _ => Task.FromResult(new ScannerDeclare(false, "Refus du banc.")), () => Task.FromResult(contexte));
        Exiger(refus.Echec == "Refus du banc." && refus.Appareils.Single().Gestes.SequenceEqual([EcranParametres.GesteDeclarer]),
            $"declarer un scanner refuse : la raison, le bouton reste ({refus.Echec})");
        var declare = await EcranParametres.DeclarerScannerAsync(recherche, "172.20.5.40",
            () => Task.FromResult(new LectureSourcesTwain(["WIA-HP Scan", "DR-S150 JU499999:172.20.5.40"], null)), Declarer,
            () => Task.FromResult(contexte with { Scanners = [new("DR-S150 JU499999:172.20.5.40", "DR-S150 JU499999:172.20.5.40", false)] }));
        var lu = declare.Appareils.Single();
        Exiger(envoyes.SequenceEqual(["DR-S150 JU499999:172.20.5.40"]) && declare.Echec is null && Etats(lu.Etapes) == "Réseau:ok,Pilote:ok,Déclaré:ok,Activé:ko"
               && lu.Gestes.SequenceEqual([EcranParametres.GesteActiver]) && lu.NomGreffe == "DR-S150 JU499999:172.20.5.40",
            $"declarer un scanner : le nom de SA source envoye, puis DECLARE au vert et « Activer » ({Etats(lu.Etapes)} ; {string.Join(",", lu.Gestes)})");
    }

    // ---- H. « Installer le pilote » d'une imprimante (Pont/InstallationImprimante.cs, EcranParametres.InstallerAsync)
    private async Task InstallationAsync()
    {
        string[] installes = ["Canon Generic PCL6 Driver", "HP LaserJet MFP M227-M231 PCL 6", "Kyocera FS-3920DN (KPDL)"];
        Exiger(InstallationImprimante.ChoisirPilote("HP ETHERNET MULTI-ENVIRONMENT", installes) == InstallationImprimante.PiloteGenerique
               && InstallationImprimante.ChoisirPilote(null, installes) == InstallationImprimante.PiloteGenerique,
            "pilote : une carte reseau sans modele (JetDirect) ou aucun modele -> le PCL6 generique de Microsoft");
        Exiger(InstallationImprimante.ChoisirPilote("HP LaserJet MFP M227fdw", installes) == "HP LaserJet MFP M227-M231 PCL 6"
               && InstallationImprimante.ChoisirPilote("Kyocera FS-3920DN", installes) == "Kyocera FS-3920DN (KPDL)",
            "pilote : le pilote deja installe de la meme marque qui porte le numero du modele");
        Exiger(InstallationImprimante.ChoisirPilote("HP Color LaserJet MFP M477fdn", installes) == InstallationImprimante.PiloteGenerique
               && InstallationImprimante.ChoisirPilote("Canon MF720C", installes) == InstallationImprimante.PiloteGenerique
               && InstallationImprimante.ChoisirPilote("HP LaserJet M2270", installes) == InstallationImprimante.PiloteGenerique,
            "pilote : un autre numero, un pilote generique d'une marque, ou un numero plus long (M2270 n'est pas M227) -> le generique (jumeaux)");

        Exiger(InstallationImprimante.NomDeFile("amitelplieuse11", "172.20.4.11", ["Amitel Exploitation"]) == "amitelplieuse11"
               && InstallationImprimante.NomDeFile("amitelplieuse11", "172.20.4.11", ["AMITELPLIEUSE11"]) == "amitelplieuse11 (172.20.4.11)"
               && InstallationImprimante.NomDeFile(@"HP\Color, 179", "10.0.0.5", []) == "HP Color 179"
               && InstallationImprimante.NomDeFile("  ", "10.0.0.5", ["10.0.0.5"]) == "10.0.0.5",
            "nom de la file : ce que l'ecran affiche ; deja pris -> suivi de l'adresse ; sans \\ ni virgule ; vide -> l'adresse");
        Exiger(InstallationImprimante.Litteral("l'accueil ’2’") == "'l''accueil ’’2’’'",
            "PowerShell : chaque apostrophe doublee, les typographiques aussi");

        // Le VRAI script, joue par PowerShell sans droits et en -WhatIf : il se lit, chaque commande accepte ses parametres, rien ne change.
        static async Task<int> PowerShell(string script, CancellationToken ct)
        {
            var info = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(info)!;
            await p.StandardOutput.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            return p.ExitCode;
        }
        var essai = await InstallationImprimante.InstallerAsync("192.0.2.77", "Banc l'imprimante", InstallationImprimante.PiloteGenerique, PowerShell, essai: true);
        Exiger(essai is { Installee: true, Nom: "Banc l'imprimante", Pilote: InstallationImprimante.PiloteGenerique, Motif: null },
            $"script : joue par PowerShell en -WhatIf (port, pilote, file) -> code 0 ({essai.Motif})");

        // Ce que Windows refuse : le message que le script ecrit, le consentement refuse, le delai.
        Task<int> Refuse(string script, CancellationToken _)
        {
            var sortie = System.Text.RegularExpressions.Regex.Match(script, @"\$sortie = '([^']+)'").Groups[1].Value;
            File.WriteAllText(sortie, "Accès refusé.");
            return Task.FromResult(1);
        }
        var refus = await InstallationImprimante.InstallerAsync("192.0.2.77", "x", "p", Refuse);
        var annulee = await InstallationImprimante.InstallerAsync("192.0.2.77", "x", "p", (_, _) => Task.FromResult(InstallationImprimante.Annulee));
        var muet = await InstallationImprimante.InstallerAsync("192.0.2.77", "x", "p", (_, _) => Task.FromResult(5));
        Exiger(refus is { Installee: false, Motif: "Windows n'a pas installé l'imprimante : Accès refusé." }
               && annulee.Motif!.StartsWith("Installation annulée") && muet.Motif!.EndsWith("échec (code 5).") && !muet.Installee,
            $"installation refusee : le message de Windows ; le consentement refuse ; un code sans message ({refus.Motif} / {annulee.Motif} / {muet.Motif})");

        // Le geste de l'ecran : la recherche connait l'adresse, la file est creee, le contexte relu la montre -> PILOTE franchi.
        var contexte = new ContexteParc([], [], [], [new("Amitel Exploitation", "Amitel Exploitation", null, "172.20.4.89")], SourcesPilotes.Aucune, false);
        var recherche = new EcranParametres.Recherche("", 0, contexte);
        recherche.Ajouter(new("172.20.4.11", true, [9100], NomReseau: "amitelplieuse11.intranet.com", Snmp: "HP ETHERNET MULTI-ENVIRONMENT,ROM none"));
        recherche.Terminer();
        var demandes = new List<string>();
        var vue = await EcranParametres.InstallerAsync(recherche, "172.20.4.11", (a, n, p) =>
        {
            demandes.Add($"{a}|{n}|{p}");
            return Task.FromResult(new ImprimanteInstallee(true, n, p, null));
        }, () => Task.FromResult(contexte with { ImprimantesPoste = [.. contexte.ImprimantesPoste, new("amitelplieuse11", "amitelplieuse11", null, "172.20.4.11")] }),
           () => installes);
        var apres = vue.Appareils.Single();
        Exiger(demandes.SequenceEqual([$"172.20.4.11|amitelplieuse11|{InstallationImprimante.PiloteGenerique}"]) && vue.Echec is null
               && apres.Etapes[1] is { Nom: EcranParametres.Pilote, Etat: EcranParametres.Ok } && apres.Gestes.Length == 0,
            $"geste : la file « amitelplieuse11 » vers 172.20.4.11 avec le generique, puis PILOTE au vert et plus de bouton ({string.Join(" ; ", demandes)} / {apres.Etapes[1].Detail})");
        var autre = new EcranParametres.Recherche("", 0, contexte);
        autre.Ajouter(new("172.20.4.12", true, [9100]));
        autre.Terminer();
        var echouee = await EcranParametres.InstallerAsync(autre, "172.20.4.12",
            (_, _, _) => Task.FromResult(new ImprimanteInstallee(false, null, null, "Installation annulée : refus.")), () => Task.FromResult(contexte), () => installes);
        var absente = await EcranParametres.InstallerAsync(recherche, "10.9.9.9", (_, _, _) => throw new InvalidOperationException("jamais"),
                                                            () => Task.FromResult(contexte), () => installes);
        Exiger(echouee.Echec == "Installation annulée : refus." && echouee.Appareils.Single().Gestes.SequenceEqual([EcranParametres.GesteInstaller])
               && absente.Echec == "10.9.9.9 n'est plus dans la liste : testez-la à nouveau.",
            $"geste refuse : la raison, le bouton reste ; une adresse que la recherche ne connait pas -> rien n'est lance ({echouee.Echec} / {absente.Echec})");

        // « Déclarer à RIG » (EcranParametres.DeclarerAsync) : la file installee est envoyee par son nom, le contexte relu la montre
        // connue de RIG -> DECLARE et ACTIVE franchis, plus de bouton ; refusee : la raison, le bouton reste ; sans file : rien d'envoye.
        var installee = contexte with { ImprimantesPoste = [.. contexte.ImprimantesPoste, new("amitelplieuse11", "amitelplieuse11", null, "172.20.4.11")],
                                        PeutActiver = true };
        var aDeclarer = new EcranParametres.Recherche("", 0, installee);
        aDeclarer.Ajouter(new("172.20.4.11", true, [9100], NomReseau: "amitelplieuse11.intranet.com"));
        aDeclarer.Terminer();
        Exiger(aDeclarer.Vue().Appareils.Single().Gestes.SequenceEqual([EcranParametres.GesteDeclarer]),
            "declarer : installee, inconnue de RIG, agent d'Amitel -> le bouton « Déclarer à RIG »");
        var declarees = new List<string>();
        var refusee = await EcranParametres.DeclarerAsync(aDeclarer, "172.20.4.11",
            n => { declarees.Add(n); return Task.FromResult(new ImprimanteDeclaree(false, "Refus du banc.")); }, () => Task.FromResult(installee));
        Exiger(refusee.Echec == "Refus du banc." && refusee.Appareils.Single().Gestes.SequenceEqual([EcranParametres.GesteDeclarer]),
            $"declarer refuse : la raison, le bouton reste ({refusee.Echec})");
        var declaree = await EcranParametres.DeclarerAsync(aDeclarer, "172.20.4.11",
            n => { declarees.Add(n); return Task.FromResult(new ImprimanteDeclaree(true, null)); },
            () => Task.FromResult(installee with { Imprimantes = ["amitelplieuse11"] }));
        string Etats(EtapeAppareil[] e) => string.Join(",", e.Select(x => $"{x.Nom}:{x.Etat}"));
        var connueRig = declaree.Appareils.Single();
        Exiger(declarees.SequenceEqual(["amitelplieuse11", "amitelplieuse11"]) && declaree.Echec is null
               && Etats(connueRig.Etapes) == "Réseau:ok,Pilote:ok,Déclaré:ok,Activé:ok" && connueRig.Gestes.Length == 0,
            $"declarer : la file « amitelplieuse11 » envoyee, puis DECLARE et ACTIVE au vert, plus de bouton ({string.Join(",", declarees)} / {Etats(connueRig.Etapes)})");
        var sansFile = await EcranParametres.DeclarerAsync(autre, "172.20.4.12", _ => throw new InvalidOperationException("jamais"), () => Task.FromResult(contexte));
        var demo = await EcranParametres.DemanderDeclarationAsync(null, null, "amitelplieuse11", CancellationToken.None);
        Exiger(sansFile.Echec == "Aucune file Windows ne mène à 172.20.4.12 : installez son pilote d'abord." && demo is { Declaree: false, Motif: not null },
            $"declarer : sans file Windows -> rien d'envoye ; demonstration -> rien, le motif ({sansFile.Echec} / {demo.Motif})");
    }

    // ---- A. Les plages
    private void Plages()
    {
        var p22 = RechercheReseau.LirePlage("172.20.4.0/22", out var e22);
        Exiger(p22 is { Nombre: 1022 } && e22 is null && RechercheReseau.EnAdresse(p22.Debut).ToString() == "172.20.4.1"
               && RechercheReseau.EnAdresse(p22.Fin).ToString() == "172.20.7.254",
            $"plages : 172.20.4.0/22 -> 172.20.4.1 a 172.20.7.254, 1 022 adresses, sans reseau ni diffusion ({p22?.Nombre})");
        var p24 = RechercheReseau.LirePlage("172.20.5.27/24", out _);
        Exiger(p24 is { Nombre: 254 } && RechercheReseau.EnAdresse(p24.Debut).ToString() == "172.20.5.1",
            "plages : une adresse quelconque du reseau (172.20.5.27/24) -> son reseau entier");
        Exiger(RechercheReseau.LirePlage("172.20.5.10-60", out _) is { Nombre: 51 } && RechercheReseau.LirePlage(" 10.0.0.5 ", out _) is { Nombre: 1 },
            "plages : « 172.20.5.10-60 » -> 51 adresses ; une adresse seule -> 1");
        var refus = new[] { "10.0.0.0/21", "1.2.3", "172.20.5.60-10", "10.0.0.0/33", "abc", "300.1.1.1" }
            .Select(t => (t, p: RechercheReseau.LirePlage(t, out var e), e)).ToArray();
        Exiger(refus.All(r => r.p is null && r.e?.StartsWith($"« {r.t} »") == true),
            $"plages : /21 (trop grande), trois nombres, fin avant le debut, /33, du texte, 300 -> refuses avec la raison ({string.Join(" | ", refus.Select(r => r.e))})");
        Exiger(RechercheReseau.LirePlage("10.0.0.0/21", out var e21) is null && e21!.Contains("/22 au plus large"),
            $"plages : /21 refusee en disant la limite ({e21})");

        var (ok, erreurs) = RechercheReseau.LirePlages("10.0.0.0/24, 10.0.0.10-20;10.0.1.7");
        Exiger(ok.Length == 3 && erreurs.Length == 0 && RechercheReseau.Adresses(ok).Length == 255,
            $"plages : virgules et points-virgules ; une adresse en double comptee une fois (255, lu {RechercheReseau.Adresses(ok).Length})");
        var (_, tropGrand) = RechercheReseau.LirePlages("10.0.0.0/22 10.1.0.0/22 10.2.0.0/22 10.3.0.0/22 10.4.0.0/22");
        Exiger(tropGrand.SequenceEqual([$"5110 adresses : la recherche en parcourt {RechercheReseau.MaxAdresses} au plus."]),
            $"plages : au-dela de {RechercheReseau.MaxAdresses} adresses, la recherche est refusee ({string.Join(" ", tropGrand)})");
        Exiger(RechercheReseau.LirePlages("  ").Erreurs.SequenceEqual(["Aucune plage d'adresses à parcourir."]), "plages : rien d'ecrit -> la raison");

        var proposees = RechercheReseau.PlagesProposees([(IPAddress.Parse("172.20.6.143"), 22)],
                                                        ["172.20.5.27", "172.20.6.218", "10.9.8.7", "10.9.8.200", "pas une adresse"]);
        Exiger(proposees.SequenceEqual(["172.20.4.0/22", "10.9.8.0/24"]),
            $"plages proposees : le /22 de la carte (ce poste, 10/12/2026), puis le /24 d'une adresse connue qu'il ne couvre pas, une fois ({string.Join(", ", proposees)})");
        var large = RechercheReseau.PlagesProposees([(IPAddress.Parse("10.1.2.3"), 16), (IPAddress.Parse("192.168.1.20"), 24)], []);
        Exiger(large.SequenceEqual(["10.1.2.0/24", "192.168.1.0/24"]),
            $"plages proposees : un reseau plus large que /22 ne garde que le /24 de la carte ({string.Join(", ", large)})");
    }

    // ---- B. La reconnaissance
    private void Reconnaissance()
    {
        var imprimante = RechercheReseau.Reconnaitre(new("10.0.0.2", true, [9100, 80], Snmp: "RICOH IM C3000 1.02", TitreWeb: "Web Image Monitor"));
        Exiger(imprimante is { Sorte: RechercheReseau.Imprimante, Modele: "RICOH IM C3000 1.02" }
               && imprimante.Services.SequenceEqual(["ping", "page web", "impression RAW (9100)", "SNMP"]),
            $"reconnaissance : port 9100 -> imprimante ; le modele SNMP passe devant le titre ({imprimante.Modele} ; {string.Join(", ", imprimante.Services)})");
        var canon = RechercheReseau.Reconnaitre(new("10.0.0.3", false, [80], TitreWeb: "Canon DR-S150 Remote UI"));
        Exiger(canon is { Sorte: RechercheReseau.Scanner, Modele: "Canon DR-S150 Remote UI" },
            $"reconnaissance : une page web au nom d'un scanner (DR-S150) -> scanner ({canon.Sorte})");
        var multi = RechercheReseau.Reconnaitre(new("10.0.0.4", true, [80, 631], Escl: "HP Color LaserJet MFP"));
        Exiger(multi is { Sorte: RechercheReseau.Multifonction, Modele: "HP Color LaserJet MFP" } && multi.Services.Contains("numérisation eSCL"),
            $"reconnaissance : IPP et eSCL -> multifonction, le modele eSCL ({multi.Sorte}, {multi.Modele})");
        var autres = new[]
        {
            RechercheReseau.Reconnaitre(new("10.0.0.5", true, [80], TitreWeb: "IIS Windows Server")),
            RechercheReseau.Reconnaitre(new("10.0.0.6", true, [443], NomReseau: "pc-raphael.amitel.local")),
        };
        Exiger(autres.All(a => a.Sorte == RechercheReseau.Autre),
            "reconnaissance : un serveur web (IIS), un poste -> ni scanner ni imprimante (jumeaux)");

        // Mesure le 10/12/2026 sur le reseau d'Amitel : des serveurs Windows ouvrent LPD (515) ; une Kyocera, une Canon MF720C, une
        // Intermec n'ouvrent QUE LPD et SNMP.
        const string windows = "Hardware: Intel64 Family 6 Model 85 Stepping 0 AT/AT COMPATIBLE - Software: Windows Version 6.3 (Build 17763 Multiprocessor Free)";
        var serveur = RechercheReseau.Reconnaitre(new("172.20.7.24", true, [515], NomReseau: "rigbatch2.intranet.com", Snmp: windows));
        var kyocera = RechercheReseau.Reconnaitre(new("172.20.4.101", true, [515], Snmp: "KYOCERA Document Solutions Printing System"));
        var serveurRaw = RechercheReseau.Reconnaitre(new("172.20.7.25", true, [9100], Snmp: windows));
        Exiger(serveur is { Sorte: RechercheReseau.Autre, Modele: null } && kyocera is { Sorte: RechercheReseau.Imprimante, Modele: "KYOCERA Document Solutions Printing System" }
               && serveurRaw.Sorte == RechercheReseau.Imprimante,
            $"reconnaissance : un serveur Windows qui n'ouvre que LPD -> ni imprimante ni modele ; une imprimante qui n'ouvre que LPD reste imprimante (jumeau) ; 9100 imprime toujours ({serveur.Sorte}, {kyocera.Sorte}, {serveurRaw.Sorte})");
        var jetdirect = RechercheReseau.Reconnaitre(new("172.20.4.11", true, [9100], Snmp: "HP ETHERNET MULTI-ENVIRONMENT,ROM none,JETDIRECT,JD149,EEPROM JDI23900042"));
        Exiger(jetdirect.Modele == "HP ETHERNET MULTI-ENVIRONMENT", $"reconnaissance : la description SNMP coupee a sa premiere virgule ({jetdirect.Modele})");

        Exiger(RechercheReseau.TitreDe("<html><head><TITLE lang=fr>  Web Image\n   Monitor &amp; Co </title>") == "Web Image Monitor & Co"
               && RechercheReseau.TitreDe("<html>sans titre</html>") is null,
            "reconnaissance : le titre d'une page, sur une ligne, entites decodees ; aucun sans balise");
        Exiger(RechercheReseau.EsclDe("<scan:ScannerCapabilities><pwg:MakeAndModel>Canon DR-S150</pwg:MakeAndModel></scan:ScannerCapabilities>") == "Canon DR-S150"
               && RechercheReseau.EsclDe("<scan:ScannerCapabilities/>") == "" && RechercheReseau.EsclDe("<html>404</html>") is null,
            "reconnaissance : eSCL -> son modele, « » sans modele, null pour une autre reponse");
    }

    // ---- C. SNMP
    private void Snmp()
    {
        byte[] attendue =
        [
            0x30, 0x29, 0x02, 0x01, 0x00, 0x04, 0x06, (byte)'p', (byte)'u', (byte)'b', (byte)'l', (byte)'i', (byte)'c',
            0xA0, 0x1C, 0x02, 0x04, 0x01, 0x02, 0x03, 0x04, 0x02, 0x01, 0x00, 0x02, 0x01, 0x00,
            0x30, 0x0E, 0x30, 0x0C, 0x06, 0x08, 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00, 0x05, 0x00,
        ];
        var requete = RechercheReseau.RequeteSnmp(0x01020304);
        Exiger(requete.SequenceEqual(attendue), $"SNMP : la requete GetRequest sysDescr.0, octet par octet ({Convert.ToHexString(requete)})");

        byte[] Reponse(byte erreur, byte typeValeur, string valeur, byte[]? oid = null)
            => RechercheReseau.Tlv(0x30, RechercheReseau.Tlv(0x02, [0x00]), RechercheReseau.Tlv(0x04, Encoding.ASCII.GetBytes("public")),
                RechercheReseau.Tlv(0xA2, RechercheReseau.Tlv(0x02, [0x01, 0x02, 0x03, 0x04]), RechercheReseau.Tlv(0x02, [erreur]), RechercheReseau.Tlv(0x02, [0x00]),
                    RechercheReseau.Tlv(0x30, RechercheReseau.Tlv(0x30, RechercheReseau.Tlv(0x06, oid ?? [0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00]),
                                                                RechercheReseau.Tlv(typeValeur, Encoding.UTF8.GetBytes(valeur))))));
        var longue = "Canon DR-S150 " + new string('x', 150);
        Exiger(RechercheReseau.ReponseSnmp(Reponse(0, 0x04, "RICOH IM C3000")) == "RICOH IM C3000"
               && RechercheReseau.ReponseSnmp(Reponse(0, 0x04, longue))?.StartsWith("Canon DR-S150 xxx") == true,
            "SNMP : la description d'une reponse, longueur courte ou longue (forme BER 0x81)");
        var refusees = new[]
        {
            RechercheReseau.ReponseSnmp(Reponse(2, 0x04, "noSuchName")),
            RechercheReseau.ReponseSnmp(Reponse(0, 0x02, "x")),
            RechercheReseau.ReponseSnmp(Reponse(0, 0x04, "autre OID", [0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x05, 0x00])),
            RechercheReseau.ReponseSnmp(Reponse(0, 0x04, "RICOH IM C3000")[..20]),
            RechercheReseau.ReponseSnmp(requete),
        };
        Exiger(refusees.All(r => r is null), "SNMP : reponse d'erreur, valeur d'un autre type, autre OID, tronquee, ou la requete elle-meme -> rien (jumeaux)");
    }

    // ---- D. Les etapes
    private static readonly SourcesPilotes AvecSource = new(true, new HashSet<string> { "10.0.0.1" });

    private void Etapes()
    {
        string Etats(EtapeAppareil[] e) => string.Join(",", e.Select(x => $"{x.Nom}:{x.Etat}"));

        var greffeOff = new ScannerGreffeLu("DR-S150 BANC:10.0.0.1", "Accueil", false);
        var (e1, s1, g1) = EcranParametres.EtapesScanner("10.0.0.1", false, null, greffeOff, AvecSource, peutActiver: true);
        Exiger(Etats(e1) == "Réseau:ko,Pilote:ok,Déclaré:ok,Activé:ko" && s1 == EcranParametres.ConseilMuet
               && g1.SequenceEqual([EcranParametres.GesteTester, EcranParametres.GesteActiver]) && e1[0].Detail == EcranParametres.MotifMuet("10.0.0.1"),
            $"etapes : muet et desactive -> le conseil du reseau d'abord, et les deux gestes (Tester, Activer) pour un agent d'Amitel ({Etats(e1)} ; {string.Join(",", g1)})");
        var (_, s2, g2) = EcranParametres.EtapesScanner("10.0.0.1", true, null, greffeOff, AvecSource, peutActiver: false);
        Exiger(s2 == EcranParametres.ConseilAmitel && g2.Length == 0,
            "etapes : repond, desactive, agent du greffe -> « Un agent d'Amitel doit l'activer », aucun geste (jumeau)");
        var (e3, s3, _) = EcranParametres.EtapesScanner("10.0.0.9", true, null, null, AvecSource, peutActiver: true);
        Exiger(Etats(e3) == "Réseau:ok,Pilote:ko,Déclaré:ko,Activé:ko" && e3[1].Detail == EcranParametres.SansSource("10.0.0.9")
               && s3 == EcranParametres.ConseilPilote("10.0.0.9"),
            $"etapes : un scanner trouve sans source de pilote -> installer le pilote pour son adresse ({s3})");
        var (e4, _, _) = EcranParametres.EtapesScanner("10.0.0.9", true, null, null, SourcesPilotes.Aucune, true);
        Exiger(e4[1].Detail == EcranParametres.SansPilote, "etapes : aucun dossier de pilotes TWAIN -> « Aucun pilote TWAIN n'est installé sur ce poste »");
        var (e5, s5, g5) = EcranParametres.EtapesScanner(null, null, new ScannerPoste("HP Scan", null), new("WIA-HP Scan", "HP", true), SourcesPilotes.Aucune, true);
        Exiger(Etats(e5) == "Réseau:inconnu,Pilote:ok,Déclaré:ok,Activé:ok" && s5 is null && g5.Length == 0,
            $"etapes : un scanner WIA sans adresse que Windows connait, declare et active -> rien ne manque ({Etats(e5)})");

        var file = new ImprimantePoste(@"\\rigedition2\Amitel Exploitation", "Amitel Exploitation", null, "172.20.4.89");
        var contexte = new ContexteParc([greffeOff], [@"\\rigedition2\Amitel Exploitation"], [new(@"\\srv\Reservee", "Réservée aux postes Amitel : elle n'est pas proposée aux agents du greffe.")],
                                        [file, new(@"\\srv\Reservee", "Reservee", null, "PRN-RESERVEE")], AvecSource, true);
        var connue = EcranParametres.Decrire(new("172.20.4.89", true, [9100], Snmp: "RICOH IM C3000"), contexte);
        Exiger(connue is { Sorte: RechercheReseau.Imprimante, Libelle: "RICOH IM C3000", Suite: null } && Etats(connue.Etapes) == "Réseau:ok,Pilote:ok,Déclaré:ok,Activé:ok"
               && connue.Etapes[1].Detail == @"Installée sur ce poste : \\rigedition2\Amitel Exploitation.",
            $"etapes imprimante : sa file Windows par l'adresse de son port, connue de RIG et proposee -> tout franchi ({Etats(connue.Etapes)})");
        var reservee = EcranParametres.Decrire(new("10.0.0.50", true, [9100], NomReseau: "prn-reservee.greffe.local"), contexte);
        Exiger(Etats(reservee.Etapes) == "Réseau:ok,Pilote:ok,Déclaré:ok,Activé:ko" && reservee.Suite!.StartsWith("Réservée aux postes Amitel"),
            $"etapes imprimante : la file trouvee par le NOM DNS de son port ; ecartee par RIG -> sa raison ({reservee.Suite})");
        var nonInstallee = EcranParametres.Decrire(new("10.0.0.51", true, [631]), contexte);
        Exiger(Etats(nonInstallee.Etapes) == "Réseau:ok,Pilote:ko,Déclaré:ko,Activé:ko" && nonInstallee.Suite!.Contains("par son adresse 10.0.0.51")
               && nonInstallee.Gestes.Length == 0,
            $"etapes imprimante : aucune file vers elle, IPP seul -> l'installer a la main, pas de bouton ({nonInstallee.Suite} ; {string.Join(",", nonInstallee.Gestes)})");
        var aInstaller = EcranParametres.Decrire(new("172.20.4.11", true, [80, 9100, 631]), contexte);
        Exiger(Etats(aInstaller.Etapes) == "Réseau:ok,Pilote:ko,Déclaré:ko,Activé:ko" && aInstaller.Suite == EcranParametres.ConseilInstaller("172.20.4.11")
               && aInstaller.Gestes.SequenceEqual([EcranParametres.GesteInstaller]) && connue.Gestes.Length == 0,
            $"etapes imprimante : aucune file vers elle, impression directe (9100) -> « Installer le pilote » ; deja installee -> aucun geste (jumeau) ({aInstaller.Suite} ; {string.Join(",", aInstaller.Gestes)})");
        var inconnueRig = EcranParametres.Decrire(new("172.20.4.89", true, [9100]),
                                                  contexte with { Imprimantes = [], Ecartees = [] });
        Exiger(inconnueRig.Etapes[2] is { Etat: EcranParametres.Ko, Detail: "Inconnue de RIG pour ce greffe." }
               && inconnueRig.Suite == EcranParametres.ConseilDeclarerImprimante(@"\\rigedition2\Amitel Exploitation")
               && inconnueRig.Gestes.SequenceEqual([EcranParametres.GesteDeclarer]),
            $"etapes imprimante : installee, absente des imprimantes du greffe, agent d'Amitel -> « Déclarer à RIG » sous le nom de sa file ({inconnueRig.Suite})");
        var inconnueAgent = EcranParametres.Decrire(new("172.20.4.89", true, [9100]),
                                                    contexte with { Imprimantes = [], Ecartees = [], PeutActiver = false });
        Exiger(inconnueAgent.Suite!.StartsWith("Déclarez-la dans les imprimantes du greffe") && inconnueAgent.Gestes.Length == 0,
            $"etapes imprimante : la meme, agent du greffe -> le conseil seul, pas de bouton (jumeau) ({inconnueAgent.Suite})");

        var scannerGreffe = EcranParametres.Decrire(new("10.0.0.1", true, [80], TitreWeb: "IIS"), contexte);
        Exiger(scannerGreffe is { Sorte: RechercheReseau.Scanner, Libelle: "Accueil", NomGreffe: "DR-S150 BANC:10.0.0.1" }
               && scannerGreffe.Gestes.SequenceEqual([EcranParametres.GesteActiver]),
            $"etapes : l'adresse d'un scanner du greffe est ce scanner, meme mal reconnu ; desactive -> « Activer » vise son nom ({scannerGreffe.Sorte}, {scannerGreffe.NomGreffe})");
        var nomme = EcranParametres.Decrire(new("172.20.4.11", true, [9100], NomReseau: "amitelplieuse11.intranet.com", Snmp: "HP ETHERNET MULTI-ENVIRONMENT,ROM none"), contexte);
        Exiger(nomme is { Libelle: "amitelplieuse11", Modele: "HP ETHERNET MULTI-ENVIRONMENT" } && EcranParametres.NomCourt(null) is null,
            $"etapes : une carte reseau generique (JetDirect) -> l'appareil se nomme par son nom DNS sans le domaine, le modele reste a cote ({nomme.Libelle} / {nomme.Modele})");
        var hp = EcranParametres.Decrire(new("172.20.4.38", true, [9100], NomReseau: "hp508140d824c9.intranet.com", Snmp: "HP Color Laser MFP 179fnw"), contexte);
        Exiger(hp.Libelle == "HP Color Laser MFP 179fnw",
            $"etapes : un vrai modele passe devant un nom DNS automatique (jumeau : {hp.Libelle})");
        // Une multifonction : ses etapes de chaque role, pour l'onglet Scanners et l'onglet Imprimantes (choix 3 du 10/12/2026).
        var mfp = EcranParametres.Decrire(new("172.20.4.89", true, [80, 9100], Escl: "HP Color LaserJet MFP M477fdn"), contexte);
        Exiger(mfp is { Sorte: RechercheReseau.Multifonction, CommeScanner: { } cs, CommeImprimante: { } ci }
               && Etats(cs.Etapes) == "Réseau:ok,Pilote:ko,Déclaré:ko,Activé:ko" && cs.Suite == EcranParametres.ConseilPilote("172.20.4.89")
               && Etats(ci.Etapes) == "Réseau:ok,Pilote:ok,Déclaré:ok,Activé:ok" && ci.Suite is null && mfp.Etapes.SequenceEqual(ci.Etapes),
            $"multifonction : comme scanner, pas de source TWAIN pour son adresse ; comme imprimante, sa file et RIG la connaissent ; ses etapes principales restent celles d'imprimante ({Etats(mfp.CommeScanner?.Etapes ?? [])} / {Etats(mfp.CommeImprimante?.Etapes ?? [])})");
        var mfpGreffe = EcranParametres.Decrire(new("10.0.0.1", true, [80, 9100], Escl: "Canon MF720C"), contexte);
        Exiger(mfpGreffe is { Sorte: RechercheReseau.Multifonction, NomGreffe: "DR-S150 BANC:10.0.0.1", CommeScanner: { } gs, CommeImprimante: not null }
               && mfpGreffe.Etapes.SequenceEqual(gs.Etapes) && gs.Gestes.SequenceEqual([EcranParametres.GesteActiver])
               && connue.CommeScanner is null && connue.CommeImprimante is null,
            "multifonction : un scanner du greffe qui imprime aussi garde ses etapes de scanner en principal (« Activer ») ; une imprimante seule n'a pas de roles (jumeau)");
        var autre = EcranParametres.Decrire(new("10.0.0.60", true, [80], TitreWeb: "IIS Windows Server"), contexte);
        var muet = EcranParametres.Decrire(new("10.0.0.61", false, []), contexte);
        Exiger(autre is { Sorte: RechercheReseau.Autre } && autre.Suite!.Contains("« IIS Windows Server »") && autre.Gestes.Length == 0
               && muet.Etapes.Single().Etat == EcranParametres.Ko && muet.Gestes.SequenceEqual([EcranParametres.GesteTester]),
            "etapes : ni scanner ni imprimante -> dit avec sa page web ; rien ne repond -> la raison et « Tester »");
        Exiger(EcranParametres.FileVers("10.0.0.7", null, [new("A", "A", null, "IP_10.0.0.70"), new("B", "B", null, null)]) is null
               && EcranParametres.FileVers("10.0.0.7", null, [new("A", "A", null, "IP_10.0.0.7")])?.Nom == "A",
            "file Windows : une autre adresse (10.0.0.70) ou un port vide ne menent pas a 10.0.0.7 (jumeau) ; IP_10.0.0.7 oui");
    }

    // ---- E. Les sources des pilotes TWAIN
    private void Pilotes()
    {
        var racine = Path.Combine(Path.GetTempPath(), "banc-twain-" + Guid.NewGuid().ToString("N"));
        try
        {
            var canon = Directory.CreateDirectory(Path.Combine(racine, "twain_32", "Canon Electronics", "DR-S150 JU410922_172.20.5.27"));
            File.WriteAllText(Path.Combine(canon.FullName, "reseau.ini"), "[Scanner]\nIP=172.20.6.218\n");
            File.WriteAllText(Path.Combine(canon.FullName, "gros.ini"), "IP=10.1.1.1\n" + new string('x', 70 * 1024));
            File.WriteAllText(Path.Combine(canon.FullName, "pilote.ds"), "IP=10.2.2.2");
            var lues = ScannersDuPoste.LireSourcesPilotes([Path.Combine(racine, "twain_32"), Path.Combine(racine, "twain_64")]);
            Exiger(lues.Lisible && lues.Adresses.Order().SequenceEqual(["172.20.5.27", "172.20.6.218"]),
                $"pilotes TWAIN : l'adresse dans le NOM d'un dossier et dans le TEXTE d'un petit reglage ; ni un gros fichier ni un .ds ({string.Join(", ", lues.Adresses.Order())})");
            var aucun = ScannersDuPoste.LireSourcesPilotes([Path.Combine(racine, "absent")]);
            Exiger(!aucun.Lisible && aucun.Adresses.Count == 0, "pilotes TWAIN : aucun dossier -> rien de lisible (jumeau)");
            // Le nom que le service DriverNetworkMonitor de Canon donne VRAIMENT a la source d'un scanner reseau : l'adresse entre deux
            // points (cree le 10/12/2026 sur ce poste par « Installer le pilote » : twain_32\Canon Electronics\DRS300.172.20.64.28.ds).
            var service = Path.Combine(racine, "twain_service");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(service, "Canon Electronics")).FullName, "DRS300.172.20.64.28.ds"), "");
            File.WriteAllText(Path.Combine(service, "Canon Electronics", "DRS300.ds"), "");
            File.WriteAllText(Path.Combine(service, "Canon Electronics", "Version 1.2.3.4.5.ds"), "");
            var duService = ScannersDuPoste.LireSourcesPilotes([service]);
            Exiger(duService.Adresses.Order().SequenceEqual(["172.20.64.28"]),
                $"pilotes TWAIN : la source de Canon « DRS300.172.20.64.28.ds » -> 172.20.64.28 ; « Version 1.2.3.4.5 » n'en donne aucune ({string.Join(", ", duService.Adresses.Order())})");
        }
        finally { Directory.Delete(racine, true); }
    }

    // ---- F. Le parcours, sonde simulee
    private async Task ParcoursAsync()
    {
        var (plages, _) = RechercheReseau.LirePlages("10.99.0.0/29");
        var adresses = RechercheReseau.Adresses(plages);
        var sondees = new System.Collections.Concurrent.ConcurrentBag<string>();
        Task<SondeAdresse> Sonder(IPAddress a, CancellationToken _)
        {
            sondees.Add(a.ToString());
            return Task.FromResult(a.ToString() switch
            {
                "10.99.0.1" => new SondeAdresse("10.99.0.1", true, [80], TitreWeb: "Canon DR-S150"),
                "10.99.0.2" => new SondeAdresse("10.99.0.2", false, [9100]),
                "10.99.0.3" => new SondeAdresse("10.99.0.3", true, [443], NomReseau: "poste-03"),
                var x => new SondeAdresse(x, false, []),
            });
        }
        var recherche = new EcranParametres.Recherche("10.99.0.0/29", adresses.Length, ContexteParc.Vide);
        var avant = recherche.Vue();
        Exiger(avant is { Total: 6, Faites: 0, Finie: false } && avant.Appareils.Length == 0, "parcours : avant de partir, 0 / 6 et pas finie");
        await recherche.ExecuterAsync(adresses, Sonder, parallelisme: 3);
        var vue = recherche.Vue();
        Exiger(vue is { Total: 6, Faites: 6, Finie: true, Autres: 1 } && sondees.Count == 6
               && vue.Appareils.Select(a => (a.Adresse, a.Sorte)).SequenceEqual([("10.99.0.1", RechercheReseau.Scanner), ("10.99.0.2", RechercheReseau.Imprimante)]),
            $"parcours : 6 adresses sondees une fois, le scanner puis l'imprimante, le poste ecarte (compte), les muettes tues ({string.Join(", ", vue.Appareils.Select(a => a.Adresse))} ; autres {vue.Autres})");
        recherche.Ajouter(new SondeAdresse("10.99.0.3", true, [443], NomReseau: "poste-03"));
        var ajout = recherche.Vue();
        Exiger(ajout.Appareils.Length == 3 && ajout.Appareils[^1] is { Adresse: "10.99.0.3", Sorte: RechercheReseau.Autre } && ajout.Autres == 0,
            "parcours : une adresse testee a la main reste dans la liste, meme ni scanner ni imprimante");

        var arretee = new EcranParametres.Recherche("x", 254, ContexteParc.Vide);
        arretee.Arret.Cancel();
        await arretee.ExecuterAsync(RechercheReseau.Adresses(RechercheReseau.LirePlages("10.98.0.0/24").Plages), Sonder);
        Exiger(arretee.Vue() is { Finie: true, Faites: 0 }, "parcours : une recherche arretee (une autre est lancee) finit sans sonder");
    }

    // ---- G. Une vraie sonde, sur ce poste
    private async Task VraieSondeAsync()
    {
        var ecoute = new TcpListener(IPAddress.Loopback, 0);
        ecoute.Start();
        var port = ((IPEndPoint)ecoute.LocalEndpoint).Port;
        using var arret = new CancellationTokenSource();
        var serveur = Task.Run(async () =>
        {
            while (!arret.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await ecoute.AcceptTcpClientAsync(arret.Token); }
                catch (OperationCanceledException) { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        try
                        {
                            var flux = client.GetStream();
                            var tampon = new byte[4096];
                            var lus = await flux.ReadAsync(tampon);
                            var ligne = Encoding.ASCII.GetString(tampon, 0, lus).Split("\r\n")[0];
                            var corps = ligne.Contains("/eSCL/ScannerCapabilities")
                                ? "<scan:ScannerCapabilities><pwg:MakeAndModel>Canon DR-S150 (eSCL)</pwg:MakeAndModel></scan:ScannerCapabilities>"
                                : "<html><head><title>Canon DR-S150</title></head></html>";
                            var octets = Encoding.UTF8.GetBytes(corps);
                            await flux.WriteAsync(Encoding.ASCII.GetBytes(
                                $"HTTP/1.1 200 OK\r\nServer: Banc-Scanner\r\nContent-Type: text/html\r\nContent-Length: {octets.Length}\r\nConnection: close\r\n\r\n"));
                            await flux.WriteAsync(octets);
                        }
                        catch (IOException) { }
                    }
                });
            }
        });
        try
        {
            var sonde = await RechercheReseau.SonderAsync(IPAddress.Loopback, CancellationToken.None, [port], port);
            var reconnu = RechercheReseau.Reconnaitre(sonde);
            Exiger(sonde is { Presente: true, TitreWeb: "Canon DR-S150", ServeurWeb: "Banc-Scanner", Escl: "Canon DR-S150 (eSCL)" }
                   && sonde.PortsOuverts.SequenceEqual([port]) && reconnu is { Sorte: RechercheReseau.Scanner, Modele: "Canon DR-S150 (eSCL)" },
                $"vraie sonde 127.0.0.1:{port} : le port ouvert, le titre, l'en-tete Server, le modele eSCL -> scanner ({sonde.TitreWeb} / {sonde.Escl} / {reconnu.Sorte})");
        }
        finally
        {
            arret.Cancel();
            ecoute.Stop();
            await serveur;
        }
        // Le meme port, ferme : la sonde ne le voit plus (le ping de 127.0.0.1 repond toujours).
        var ferme = await RechercheReseau.SonderAsync(IPAddress.Loopback, CancellationToken.None, [port], port);
        Exiger(ferme.PortsOuverts.Length == 0 && ferme.TitreWeb is null && ferme.Escl is null,
            $"vraie sonde : le port ferme n'est pas vu, aucune page lue (jumeau ; ouverts : {string.Join(",", ferme.PortsOuverts)})");
    }
}
