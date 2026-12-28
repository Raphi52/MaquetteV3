using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Livraison;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;

namespace SocleLivraisonCheck;

/// <summary>
/// LA MISE EN SERVICE D'UN GREFFE (lot 12 du plan-30d57fd7, 26/12/2026, docs/exploitation/mise-en-service.md) : un controle par defaut trouve en jouant la marche a suivre
/// pour de vrai. Une vague qui continue apres un echec, un retour pendant que le serveur sert encore la base, deux versions de base servies, la restauration a l'heure,
/// les droits du compte de service, les reglages du site, l'accuse d'envoi.
/// </summary>
internal static class MiseEnService
{
    public static async Task JouerAsync(Action<bool, string> exiger, string racine, string temp, string commune, CatalogueGreffes catalogue, PaquetLivraison p1, PaquetLivraison p3,
                                        BaseJetable enPanne, BaseJetable saine, string versionP1)
    {
        Console.WriteLine("--- Mise en service : vague et versions");
        // Un greffe encore dans RIG v2 : au catalogue, sans base V3.
        await ExecuterAsync(commune, "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "SELECT '9999', N'Pas encore cree', Serveur, 'RIG_9999', 'RIGV3_9999', 0, 1, Fuseau, 'banc', SYSUTCDATETIME() FROM soc.Greffe WHERE CodeGreffe = '9871';");
        // Le serveur sert le greffe pendant la livraison : ses connexions reviennent sans cesse, sur la base qui echoue comme sur l'autre.
        using var fin = new CancellationTokenSource();
        var servies = 0;
        var trafic = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            while (!fin.IsCancellationRequested)
                try
                {
                    await using var cn = new SqlConnection(enPanne.Connexion);
                    await cn.OpenAsync();
                    await using var cmd = new SqlCommand("SELECT COUNT(*) FROM soc.Greffe;", cn);
                    await cmd.ExecuteScalarAsync();
                    Interlocked.Increment(ref servies);
                }
                catch (SqlException) { }
        })).ToList();
        var rapport = await new Livreur(catalogue).LivrerAsync(p3, Vague.OutreMer);
        fin.Cancel();
        await Task.WhenAll(trafic);
        exiger(!rapport.Reussie && rapport.ArretSur is null && rapport.EnDefaut.SequenceEqual(["9711"]) && rapport.Bases[0].Revenue
               && await VersionAsync(enPanne) == versionP1 && rapport.Bases[1].Resultat == Resultats.Livree && await VersionAsync(saine) == p3.Version,
            $"Vague : 9711 echoue et revient en {versionP1} sous trafic ({servies} lectures servies), 9871 recoit quand meme {p3.Version}");
        exiger(rapport.Bases.Single(b => b.Greffe == "9999").Resultat == Resultats.NonTouchee, "Vague : un greffe dont la base V3 n'est pas encore creee est passe, sans compter comme un echec");
        exiger(rapport.Texte().Contains("9711") && rapport.Texte().Contains("NON livree"), "Vague : le compte rendu nomme le greffe a reprendre");

        exiger(VersionV3.BaseServie("2026.2.0", "2026.1.0", "2026.1.0") && VersionV3.BaseServie("2026.2.0", "2026.1.0", "2026.2.0")
               && !VersionV3.BaseServie("2026.2.0", "2026.1.0", "2026.2.1") && !VersionV3.BaseServie("2026.2.0", "2026.1.0", "2026.0.9"),
            "Versions : un serveur sert deux versions de base a la fois (la sienne et les plus anciennes jusqu'au minimum) ; jamais une plus recente ni une trop ancienne");

        await using (var neuve = await BaseJetable.CreerAsync("SLCommuneNeuve"))
        {
            var r = await new Livreur(catalogue).LivrerCommuneAsync(p1, neuve.Connexion);
            exiger(r.Reussie && await VersionAsync(neuve) == p1.Version, $"Base commune : livree par le meme outil, elle porte sa version ({p1.Version})");
            await DroitsAsync(exiger, neuve);
            // Le premier compte d'Amitel d'une base commune neuve vient d'un greffe passe.
            await using var passe = await BaseJetable.CreerAsync("SLComptes");
            await Migrateur.AppliquerAsync(passe.Connexion, Path.Combine(racine, "Base", "migrations"));
            await ExecuterAsync(passe.Connexion, "INSERT soc.Service (CodeGreffe, Abrege, Nom) VALUES ('9101', 'S', 'S'); DECLARE @s int = SCOPE_IDENTITY(); " +
                "IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = 'ROLE_BANC') INSERT soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur) VALUES ('ROLE_BANC', 'banc', 1, 0); " +
                "INSERT soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur, EstAssistance) VALUES ('banc.amitel', 'A', 'A', 'AA', 'MR', '9101', @s, 0, 1, 1, 0), " +
                "('banc.agent', 'B', 'B', 'BB', 'MR', '9101', @s, 0, 0, 0, 0); INSERT soc.CompteRole (IdCompte, Role) SELECT Id, 'ROLE_BANC' FROM soc.Compte WHERE CompteWindows LIKE 'banc.%';");
            var repris = await ComptesAmitel.ReprendreAsync(neuve.Connexion, passe.Connexion, null);
            var encore = await ComptesAmitel.ReprendreAsync(neuve.Connexion, passe.Connexion, null);
            exiger(repris.SequenceEqual(["banc.amitel"]) && encore.Count == 0
                   && (int)(await ScalaireAsync(neuve.Connexion, "SELECT COUNT(*) FROM soc.Compte c JOIN soc.CompteRole r ON r.IdCompte = c.Id WHERE c.EstAmitel = 1 AND c.EstAdministrateur = 1 AND r.Role = 'ROLE_BANC';"))! == 1
                   && await LeverAsync(() => ComptesAmitel.ReprendreAsync(neuve.Connexion, passe.Connexion, ["banc.agent"])) is ArgumentException,
                "Comptes d'Amitel : la base commune neuve recoit le compte marque et son role, une seule fois ; un agent du greffe est refuse");
        }
        // Une base RIG v2 dans un autre classement que celui du paquet : la base V3 le reprend, sa deuxieme livraison ne doit pas y voir un ecart.
        await using (var autre = await BaseJetable.CreerAsync("SLAutreClassement"))
        {
            await using (var cn = new SqlConnection(BaseJetable.ServeurDesBancs()))
            {
                await cn.OpenAsync();
                await using var cmd = new SqlCommand($"ALTER DATABASE [{autre.Nom}] COLLATE SQL_Latin1_General_CP1_CI_AS;", cn);
                await cmd.ExecuteNonQueryAsync();
            }
            var un = await new Livreur(catalogue).LivrerCommuneAsync(p1, autre.Connexion);
            var deux = await new Livreur(catalogue).LivrerCommuneAsync(p3, autre.Connexion);
            exiger(un.Reussie && deux.Reussie && await VersionAsync(autre) == p3.Version,
                $"Classement : une base au classement de sa RIG v2 se livre deux fois de suite sans ecart ({deux.Texte().Split('\n').Last(l => l.Length > 0).Trim()})");
        }
        await RestaurationAsync(exiger, racine);
        await ReglagesAsync(exiger, racine, temp, catalogue);
        await AccuseAsync(exiger, racine, temp);
        var configurationVerifiee = Sites.ConfigurationServeur(new Site("banc", "banc", ["SQL"], new BaseCommuneSite("SQL", "C"), null, CertificatVerifie: true));
        exiger(Regex.Matches(configurationVerifiee, "Encrypt=True;TrustServerCertificate=False").Count == 2 && !configurationVerifiee.Contains("TrustServerCertificate=True"),
            "Connexion chiffree : un site au certificat reconnu le verifie, pour la base commune comme pour les greffes");
        const string sql = "Violation of PRIMARY KEY constraint 'PK_X'. The duplicate key value is (DURAND, Jean (fils)).\nThe statement has been terminated. | " +
                           "String or binary data would be truncated in table 't', column 'c'. Truncated value: 'DURAND'. | Conversion failed when converting the nvarchar value 'DURAND d'Or' to data type int. | " +
                           "La valeur de clé dupliquée est (DURAND). | Échec de la conversion de la valeur varchar 'DURAND' en type de données int.";
        var masque = RigV3.Serveur.Socle.Supervision.Nettoyage.Texte(sql, 4000)!;
        exiger(!masque.Contains("DURAND") && !masque.Contains("Jean") && masque.Contains("PK_X") && masque.Contains("terminated"), $"Journaux : la valeur que SQL Server cite n'est pas ecrite, la cause reste ({masque[..90]}…)");
        // Publie avec « -r win-x64 », l'outil change de dossier de sortie : le paquet du serveur, qui le prend dans le dossier sans plateforme, ne se construisait plus.
        exiger(File.ReadAllText(Path.Combine(racine, "Outils", "ConversionCourrier", "ConversionCourrier.csproj")).Contains("<AppendRuntimeIdentifierToOutputPath>false<"),
            "Paquet serveur : l'outil de conversion des courriers sort au meme endroit, publie pour Windows ou non");
        exiger(Regex.IsMatch(File.ReadAllText(Path.Combine(racine, "Serveur", "RigV3.Serveur.csproj")), "appsettings\\.Development\\.json\"\\s+CopyToPublishDirectory=\"Never\""),
            "Paquet serveur : les reglages de developpement n'y partent pas");
        // SET IDENTITY_INSERT demande le droit de modifier la table : refuse au compte de service, il ferait echouer le traitement chez un greffe seulement.
        var fautifs = Directory.EnumerateFiles(Path.Combine(racine, "Serveur", "Socle"), "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadLines(f).Any(l => Regex.IsMatch(l, @"SET IDENTITY_INSERT \S+ ON|TRUNCATE TABLE (?!#)") && !Regex.IsMatch(l, @"^\s*(//|--|\*)"))).Select(Path.GetFileName).ToList();
        exiger(fautifs.Count == 0, $"Droits : aucun traitement du serveur ne demande un droit que son compte n'a pas ({string.Join(", ", fautifs)})");
    }

    private static async Task DroitsAsync(Action<bool, string> exiger, BaseJetable b)
    {
        Console.WriteLine("--- Mise en service : droits du compte de service");
        var compte = "rigv3_banc_" + Guid.NewGuid().ToString("N")[..8];
        var passe = "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        await ExecuterAsync(b.Connexion, $"CREATE LOGIN [{compte}] WITH PASSWORD = '{passe}';");
        try
        {
            var avant = await Bases.DonnerAsync(compte, [b.Connexion], poser: false);
            var pose = await Bases.DonnerAsync(compte, [b.Connexion], poser: true);
            exiger(avant.Problemes.Count == 1 && pose.Problemes.Count == 0, "Droits : le controle dit le role manquant, la pose le donne et ne laisse aucun probleme");
            var sien = new SqlConnectionStringBuilder(b.Connexion) { UserID = compte, Password = passe, Pooling = false }.ConnectionString;
            var refus = 0;
            foreach (var interdit in new[] { "CREATE TABLE dbo.Essai (Id int);", "DROP TABLE soc.Greffe;", "ALTER ROLE rigv3_serveur ADD MEMBER guest;", "SHUTDOWN;", $"BACKUP DATABASE [{b.Nom}] TO DISK = 'x.bak';" })
                try { await ExecuterAsync(sien, interdit); }
                catch (SqlException) { refus++; }
            await ExecuterAsync(sien, "SELECT TOP (1) 1 FROM soc.Greffe;");
            exiger(refus == 5, $"Droits : le compte lit, et la base lui refuse creer, supprimer, donner un droit, arreter, sauvegarder ({refus}/5)");
            await ExecuterAsync(b.Connexion, $"ALTER ROLE db_owner ADD MEMBER [{compte}];");
            exiger((await Bases.DonnerAsync(compte, [b.Connexion], poser: false)).Problemes is [var trop] && trop.Contains("db_owner"), "Droits (jumeau) : un compte proprietaire de la base est signale, de trop");
        }
        finally { await ExecuterAsync(b.Connexion, $"DROP USER IF EXISTS [{compte}]; DROP LOGIN [{compte}];"); }
    }

    private static async Task RestaurationAsync(Action<bool, string> exiger, string racine)
    {
        Console.WriteLine("--- Mise en service : sauvegarde et restauration a l'heure");
        await using var b = await BaseJetable.CreerAsync("SLSauvegarde");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var dossier = (string)(await ScalaireAsync(b.Connexion, "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'));"))!;
        await ExecuterAsync(b.Connexion, $"ALTER DATABASE [{b.Nom}] SET RECOVERY SIMPLE;");
        exiger(await LeverAsync(() => Sauvegardes.SauvegarderAsync(b.Connexion, Sauvegardes.Complete, dossier)) is InvalidOperationException s && s.Message.Contains("RECOVERY FULL"),
            "Sauvegarde : une base sans journal complet est refusee, avec le geste a faire (la restauration a l'heure y serait impossible)");
        await ExecuterAsync(b.Connexion, $"ALTER DATABASE [{b.Nom}] SET RECOVERY FULL;");
        exiger(await LeverAsync(() => Sauvegardes.SauvegarderAsync(b.Connexion, Sauvegardes.Journal, dossier)) is InvalidOperationException, "Sauvegarde : le journal avant toute complete est refuse");

        var chaines = new ServiceChaines(new CoffreMemoire());
        var fichiers = new List<string>();
        string? remplacee = null;
        async Task<MaillonSigne> Signer(string connexion, int n)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            var m = await chaines.SignerFactureAsync(cn, tx, new PieceFacture($"BANC-{n:0000}", "FACTURE", DateTime.Now, 10m * n, "Client du banc", "80000", null, [new LigneTva(20m, 10m * n)]));
            await tx.CommitAsync();
            return m;
        }
        static async Task<int> Numero(string connexion)
            => (int)(await ScalaireAsync(connexion, "DECLARE @n varchar(40), @c int; EXEC num.Attribuer @Type = 'RC6', @Annee = 2026, @Numero = @n OUTPUT, @Chrono = @c OUTPUT; SELECT @c;"))!;
        try
        {
            await using (var cn = new SqlConnection(b.Connexion))
            {
                await cn.OpenAsync();
                await chaines.OuvrirAsync(cn, "9101", "Romance Standard Time", "banc", null);
            }
            await ExecuterAsync(b.Connexion, "INSERT num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut, Chrono) VALUES ('RC6', 2026, 0, 'LASC', 2, 'F', '/', 6, 1, 179);");
            await Signer(b.Connexion, 1);
            await Numero(b.Connexion);
            await Task.Delay(1100);
            fichiers.Add((await Sauvegardes.SauvegarderAsync(b.Connexion, Sauvegardes.Complete, dossier)).Fichier);
            var calme = await Sauvegardes.EtatAsync(b.Connexion, TimeSpan.FromHours(26), TimeSpan.FromMinutes(30), 0);
            var retard = await Sauvegardes.EtatAsync(b.Connexion, TimeSpan.Zero, TimeSpan.Zero, 1e9);
            exiger(calme.Problemes.Count == 0 && calme.Complete is not null && retard.Problemes.Count == 3, $"Sauvegarde : le controle se tait quand tout est fait, et dit le retard de la complete, celui du journal et le disque plein ({string.Join(" ; ", retard.Problemes)})");
            await Task.Delay(2100);
            await Signer(b.Connexion, 2);
            var numeroAvant = await Numero(b.Connexion);
            fichiers.Add((await Sauvegardes.SauvegarderAsync(b.Connexion, Sauvegardes.Journal, dossier)).Fichier);
            await Signer(b.Connexion, 3);
            await Task.Delay(200);
            var heure = (DateTime)(await ScalaireAsync(b.Connexion, "SELECT SYSDATETIME();"))!;
            // SQL Server date ses sauvegardes a la seconde : le journal qui suit doit finir dans une seconde d'apres l'heure voulue.
            await Task.Delay(1200);
            await Signer(b.Connexion, 4);
            await Numero(b.Connexion);

            exiger(await LeverAsync(() => Sauvegardes.RestaurerAsync(b.Connexion, heure, b.Nom + "_trop_tot")) is InvalidOperationException tot && tot.Message.Contains("--type journal")
                   && await ScalaireAsync(b.Connexion, $"SELECT DB_ID('{b.Nom}_trop_tot');") is null,
                "Restauration : une heure que les journaux sauvegardes ne couvrent pas encore est refusee, avec le geste a faire ; aucune base laissee");
            fichiers.Add((await Sauvegardes.SauvegarderAsync(b.Connexion, Sauvegardes.Journal, dossier)).Fichier);

            var vers = b.Nom + "_restauree";
            var r = await Sauvegardes.RestaurerAsync(b.Connexion, heure, vers);
            var rendue = new SqlConnectionStringBuilder(b.Connexion) { InitialCatalog = vers }.ConnectionString;
            remplacee = vers;
            var factures = (string)(await ScalaireAsync(rendue, "SELECT STRING_AGG(Numero, ',') WITHIN GROUP (ORDER BY Seq) FROM soc.FactureSignee;"))!;
            exiger(r.Fichiers.Count == 3 && factures == "BANC-0001,BANC-0002,BANC-0003" && r.Problemes.Count == 0 && r.Maillons >= 4,
                $"Restauration a {heure:HH:mm:ss.fff} : la complete et 2 journaux, les 3 factures d'avant l'heure et pas la 4e ({factures}), {r.Maillons} maillons verifies sans ecart");
            exiger((string)(await ScalaireAsync(b.Connexion, "SELECT STRING_AGG(Numero, ',') WITHIN GROUP (ORDER BY Seq) FROM soc.FactureSignee;"))! == "BANC-0001,BANC-0002,BANC-0003,BANC-0004",
                "Restauration : la base en service n'a pas bouge");
            var suivant = await Numero(rendue);
            var maillon = await Signer(rendue, 5);
            await using (var cn = new SqlConnection(rendue))
            {
                await cn.OpenAsync();
                var apres = await Sauvegardes.ControlerAsync(cn);
                exiger(suivant == numeroAvant + 1 && maillon.Seq == 4 && apres.Problemes.Count == 0,
                    $"Restauration : la numerotation reprend sans trou ({numeroAvant} -> {suivant}), la facture suivante est le maillon {maillon.Seq}, la chaine reste valide");
            }
            // Contre-epreuve : un controle qui ne verrait rien ne prouverait rien.
            await ExecuterAsync(rendue, "DISABLE TRIGGER ALL ON soc.FactureSignee; UPDATE soc.FactureSignee SET MontantTtc += 1 WHERE Seq = 2; ENABLE TRIGGER ALL ON soc.FactureSignee; " +
                                        "UPDATE num.Compteur SET Chrono = Chrono - 1 WHERE Type = 'RC6' AND Annee = 2026;");
            await using (var cn = new SqlConnection(rendue))
            {
                await cn.OpenAsync();
                var fausse = (await Sauvegardes.ControlerAsync(cn)).Problemes;
                exiger(fausse.Any(p => p.StartsWith("chaine")) && fausse.Any(p => p.StartsWith("compteur RC6")), $"Restauration (contre-epreuve) : un montant change et un compteur en arriere sont dits ({string.Join(" ; ", fausse)[..Math.Min(110, string.Join(" ; ", fausse).Length)]}…)");
            }
            SqlConnection.ClearAllPools();
            remplacee = await Sauvegardes.RemplacerAsync(b.Connexion, vers);
            exiger((int)(await ScalaireAsync(b.Connexion, "SELECT COUNT(*) FROM soc.FactureSignee WHERE Numero = 'BANC-0005';"))! == 1
                   && (int)(await ScalaireAsync(new SqlConnectionStringBuilder(b.Connexion) { InitialCatalog = remplacee }.ConnectionString, "SELECT COUNT(*) FROM soc.FactureSignee WHERE Numero = 'BANC-0004';"))! == 1,
                "Restauration : --remplacer met la base rendue en service, l'ancienne est gardee entiere a cote");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var master = new SqlConnection(new SqlConnectionStringBuilder(b.Connexion) { InitialCatalog = "master" }.ConnectionString);
            await master.OpenAsync();
            foreach (var nom in new[] { b.Nom + "_restauree", b.Nom + "_trop_tot", remplacee }.OfType<string>().Distinct()) await BaseJetable.SupprimerAvecInstantanesAsync(master, nom);
            foreach (var f in fichiers)
            {
                await using var cmd = new SqlCommand("EXEC sys.xp_delete_files @f;", master);
                cmd.Parameters.AddWithValue("@f", f);
                await cmd.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task ReglagesAsync(Action<bool, string> exiger, string racine, string temp, CatalogueGreffes catalogue)
    {
        Console.WriteLine("--- Mise en service : reglages du site");
        // La liste vient du code ; ce controle la compare aux cles que les sources lisent vraiment : un echange neuf hors de la regle le fait tomber.
        var ecrites = Directory.GetFiles(Path.Combine(racine, "Serveur"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"((?:Echanges|Exploitation):[A-Za-z:]*Greffes)\"").Select(m => m.Groups[1].Value)).Distinct().ToList();
        var oubliees = ecrites.Except(ReglagesDuSite.Interrupteurs).ToList();
        exiger(ecrites.Count > 10 && oubliees.Count == 0, $"Echanges : {ReglagesDuSite.Interrupteurs.Count} interrupteurs listes, aucun oublie des {ecrites.Count} ecrits dans les sources ({string.Join(", ", oubliees)})");

        var texte = ReglagesDuSite.Poser("""{ "Echanges": { "Bodacc": { "Dossier": "D:\\x" } } }""", ReglagesDuSite.Choisir("Bodacc"), "8002", true);
        texte = ReglagesDuSite.Poser(texte, ReglagesDuSite.Choisir("Bodacc"), "0101", true);
        var j = JsonNode.Parse(texte)!["Echanges"]!["Bodacc"]!;
        var eteint = JsonNode.Parse(ReglagesDuSite.Poser(texte, ReglagesDuSite.Choisir("Bodacc"), "8002", false))!["Echanges"]!["Bodacc"]!;
        exiger((string)j["Greffes"]! == "0101,8002" && (string)j["Dossier"]! == "D:\\x" && (string)eteint["Greffes"]! == "0101",
            "Echanges : allumer puis eteindre un greffe laisse les autres greffes et les autres reglages");
        exiger(await LeverAsync(() => { ReglagesDuSite.Choisir("Bodac"); return Task.CompletedTask; }) is ArgumentException inconnu && inconnu.Message.Contains("Bodacc"), "Echanges : un nom inconnu est refuse, avec la liste");

        var site = Path.Combine(temp, "site");
        Directory.CreateDirectory(Path.Combine(site, "versions", "2026.1.0"));
        var fichier = Path.Combine(site, ReglagesDuSite.NomFichier);
        exiger(ReglagesDuSite.Chemin(Path.Combine(site, "versions", "2026.1.0") + "\\") == fichier && ReglagesDuSite.Chemin(AppContext.BaseDirectory) is null,
            "Reglages du site : ils vivent a cote des versions, donc survivent a une mise a jour ; aucun en developpement");
        await File.WriteAllTextAsync(fichier, texte);
        var c = new ConfigurationManager();
        var duPaquet = Path.Combine(site, "versions", "2026.1.0", "appsettings.json");
        await File.WriteAllTextAsync(duPaquet, """{ "Echanges": { "Bodacc": { "Greffes": "", "Dossier": "paquet" } } }""");
        c.AddJsonFile(duPaquet);
        c.AddInMemoryCollection(new Dictionary<string, string?> { ["Echanges:Bodacc:Dossier"] = "service" });   // la place de l'environnement du service
        ReglagesDuSite.Brancher(c, fichier);
        exiger(ReglagesDuSite.Etat(c, "8002").Count(e => e.Allume) == 1 && c["Echanges:Bodacc:Dossier"] == "service",
            "Reglages du site : le serveur les lit, devant ceux du paquet et derriere l'environnement du service");
        await File.WriteAllTextAsync(fichier, "{ casse");
        exiger(await LeverAsync(() => { ReglagesDuSite.Brancher(new ConfigurationManager(), fichier); return Task.CompletedTask; }) is { } illisible && illisible.ToString().Contains(ReglagesDuSite.NomFichier),
            "Reglages du site : un fichier illisible arrete le demarrage en le nommant, il n'eteint pas les echanges en silence");
        File.Delete(fichier);

        var refus = await LeverAsync(() => Exploitation.EchangesAsync("9871", site, "tous", null, catalogue, TextWriter.Null, default));
        exiger(refus is InvalidOperationException && refus.Message.Contains("n'est pas passe") && !File.Exists(fichier),
            "Echanges : rien ne s'allume pour un greffe encore dans RIG v2 (le partenaire recevrait tout deux fois), rien n'est ecrit");
    }

    private static async Task AccuseAsync(Action<bool, string> exiger, string racine, string temp)
    {
        Console.WriteLine("--- Mise en service : accuse d'envoi");
        var dossier = Path.Combine(temp, "accuses");
        Directory.CreateDirectory(dossier);
        var ecrit = Exploitation.EcrireAccuse(dossier, "\"NomFichier=D:\\cft\\BDC0001.xml;CodeEdi=BODACC;Infos=idf1;Id=A123;Resultat=1\"");
        exiger(File.Exists(ecrit) && Directory.GetFiles(dossier).Length == 1, "Accuse : un seul fichier, sous le nom que la V3 lit");
        exiger(await LeverAsync(() => { Exploitation.EcrireAccuse(dossier, "NomFichier=a;Infos=b;Id=c;Resultat=2"); return Task.CompletedTask; }) is ArgumentException && Directory.GetFiles(dossier).Length == 1,
            "Accuse : une ligne incomplete ou un resultat autre que 0 ou 1 est refuse, rien n'est ecrit");

        // Lu par le vrai lecteur : le flux n'existe pas dans cette base, le refus doit porter sur CELA et plus sur la ligne.
        await using var b = await BaseJetable.CreerAsync("SLAccuse");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();
        var lus = await TransportFichiers.LireAccusesAsync(cn, new ReglagesTransport([], dossier, 1, TimeSpan.FromHours(24), DateTime.Now), () => DateTime.Now, default);
        Console.WriteLine("  " + string.Join(" ; ", lus));
        exiger(!File.Exists(ecrit) && lus is [var motif] && motif.Contains("BDC0001.xml") && !motif.Contains("illisible") && !motif.Contains("Resultat"),
            "Accuse : la V3 lit la ligne ecrite par la commande et cherche son fichier (inconnu ici, donc dit et range a part)");
    }

    private static async Task<string?> VersionAsync(BaseJetable b)
    {
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();
        return await JournalLivraisons.VersionAsync(cn);
    }

    private static async Task<Exception?> LeverAsync(Func<Task> action)
    {
        try { await action(); return null; }
        catch (Exception e) { return e; }
    }

    private static async Task ExecuterAsync(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalaireAsync(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        return await cmd.ExecuteScalarAsync() is var v && v is DBNull ? null : v;
    }

    private sealed class CoffreMemoire : ICoffreCles
    {
        private readonly ConcurrentDictionary<string, ECDsa> cles = new();
        public ECDsa CleDuGreffe(string codeGreffe) => cles.GetOrAdd(codeGreffe, _ => ECDsa.Create(ECCurve.NamedCurves.nistP256));
        public string Conteneur(string codeGreffe) => $"memoire du banc SocleLivraisonCheck ({codeGreffe})";
    }
}
