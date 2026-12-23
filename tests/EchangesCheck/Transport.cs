using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using B = BancBodacc;

// Section « TRANSPORT » du banc des echanges (lot 14 du plan-9ec7f16d, 23/12/2026) : TransportFichiers.cs contre une DOUBLURE LOCALE du transport (CFT, SFTP). La
// doublure prend les fichiers de son dossier, garde ce qu'elle a recu, et rend l'accuse que la procedure CFT de RIG v2 donne a EdiResultatEnvoi.exe. Rien ne sort du
// poste : des dossiers temporaires. Chaque fichier recu est compte : jamais deux fois le meme sans accuse negatif.
internal static class BancTransport
{
    /// <summary>Le partenaire : il vide le dossier surveille, a son rythme.</summary>
    private sealed class Partenaire(string dossier, string accuses)
    {
        public readonly List<(string Nom, byte[] Octets)> Recus = [];

        public void Prendre()
        {
            foreach (var f in Directory.GetFiles(dossier)) { Recus.Add((Path.GetFileName(f), File.ReadAllBytes(f))); File.Delete(f); }
        }

        private int numero;
        public void Accuser(string nom, string edi, bool reussi, string? contenu = null)
            => File.WriteAllText(Path.Combine(accuses, $"accuse-{++numero:000}.txt"),
                contenu ?? $"\"NomFichier=\\\\serveur\\queue\\{nom};CodeEdi={edi};Infos=FB29;Id=IDT{numero:000};Resultat={(reussi ? 1 : 0)}\"");
    }

    public static async Task JouerAsync(string racine, Action<bool, string> exigerTout)
    {
        Console.WriteLine();
        Console.WriteLine("--- Transport des fichiers (lot 14 du plan-9ec7f16d) : depot, reprise, accuse, contre une doublure locale");
        void Exiger(bool ok, string quoi) => exigerTout(ok, "TRANSPORT : " + quoi);

        // --- Les reglages : eteint par defaut ; allume, chaque reglage manquant est refuse, son jumeau complet accepte.
        IConfiguration Config(params (string, string?)[] cles) => new ConfigurationBuilder().AddInMemoryCollection(cles.ToDictionary(c => c.Item1, c => c.Item2)).Build();
        string Refus(params (string, string?)[] cles) { try { ReglagesTransport.Depuis(Config(cles)); return ""; } catch (InvalidOperationException e) { return e.Message; } }
        (string, string?) Actif = (ReglagesTransport.CleActif, "1"), Depot = (ReglagesTransport.CleDepots + ":BDF_RCS", @"X:\depot"), Accuses = (ReglagesTransport.CleAccuses, @"X:\accuses"), Jour = (ReglagesTransport.CleMiseEnService, "2026-12-01");
        Exiger(!ReglagesTransport.Depuis(Config()).Actif && !ReglagesTransport.Depuis(Config(Depot, Accuses, Jour)).Actif && !ReglagesTransport.Depuis(Config((ReglagesTransport.CleActif, "0"), Depot, Accuses, Jour)).Actif,
            "eteint par defaut, et meme tout regle tant que « Actif » ne vaut pas 1");
        Exiger(Refus(Actif, Accuses, Jour).Contains(ReglagesTransport.CleDepots) && Refus(Actif, Depot, Jour).Contains(ReglagesTransport.CleAccuses) && Refus(Actif, Depot, Accuses).Contains(ReglagesTransport.CleMiseEnService)
               && Refus(Actif, Depot, Accuses, (ReglagesTransport.CleMiseEnService, "01/12/2026")).Contains("aaaa-mm-jj") && Refus(Actif, Depot, Accuses, Jour, (ReglagesTransport.CleEssais, "0")).Contains(ReglagesTransport.CleEssais)
               && Refus(Actif, Depot, Accuses, Jour) == "" && Refus(Actif, Depot, Accuses, Jour, (ReglagesTransport.CleEssais, "1")) == "",
            "allume, un reglage manquant ou illisible est refuse en le nommant (dossier de depot, accuses, mise en service, essais) ; complet, accepte");

        var tmp = Directory.CreateTempSubdirectory("EchangesTransport_").FullName;
        try
        {
            await using var commune = await BaseJetable.CreerAsync("Transport");
            await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
            var b = new BaseRig(commune.Connexion);
            string depot = Path.Combine(tmp, "FB29"), accuses = Path.Combine(tmp, "accuses");
            Directory.CreateDirectory(depot);
            Directory.CreateDirectory(accuses);
            var partenaire = new Partenaire(depot, accuses);
            var le = new DateTime(2026, 12, 23, 18, 0, 0);
            ReglagesTransport Reglages(int essais = 1) => new([new("BDF_RCS", depot), new("BODACC_A", depot)], accuses, essais, TimeSpan.FromHours(24), new DateTime(2026, 12, 1));
            async Task<int> Fichier(string nom, string edi = "BDF_RCS", int etat = 1, DateTime? cree = null)
                => Convert.ToInt32(await B.Scalaire(commune.Connexion, $"INSERT INTO edi.FichierSortant (CodeEdi, Etat, Nom, Type, Contenu, CreeLe) VALUES ('{edi}', {etat}, '{nom}', 'TXT', CONVERT(varbinary(max), '{nom} contenu'), '{cree ?? le:yyyyMMdd HH:mm}'); SELECT SCOPE_IDENTITY();"), CultureInfo.InvariantCulture);
            async Task<(List<string> Deposes, List<string> Erreurs)> Deposer(ReglagesTransport? r = null) { await using var cn = await b.OuvrirAsync(); return await TransportFichiers.DeposerAsync(cn, r ?? Reglages(), () => le, default); }
            async Task<List<string>> Lire() { await using var cn = await b.OuvrirAsync(); return await TransportFichiers.LireAccusesAsync(cn, Reglages(), () => le, default); }
            async Task<string> Etat(int id) => string.Join("|", (await B.Lignes(commune.Connexion, $"SELECT f.Etat, f.IdfCft, f.Erreur, t.Essai, CASE WHEN t.DeposeLe IS NULL THEN 0 ELSE 1 END, t.EstReussi, t.IdEnvoi FROM edi.FichierSortant AS f LEFT JOIN edi.Transport AS t ON t.IdFichier = f.Id WHERE f.Id = {id}"))[0]);
            int Recus(string nom) => partenaire.Recus.Count(r => r.Nom == nom);

            // --- 1. Le depot, et ce qui ne part pas.
            var a = await Fichier("A.TXT");
            var (ancien, autre, annule, erreur, corrige) = (await Fichier("ANCIEN.TXT", cree: new DateTime(2026, 11, 30, 23, 59, 0)), await Fichier("AUTRE.TXT", "INPI_DCA"), await Fichier("ANNULE.TXT", etat: 0), await Fichier("ERREUR.TXT", etat: 6), await Fichier("DEJA.TXT", etat: 3));
            var premier = await Deposer();
            partenaire.Prendre();
            Exiger(premier.Deposes.SequenceEqual(["A.TXT"]) && premier.Erreurs.Count == 0 && partenaire.Recus.Single() is var r1 && r1.Nom == "A.TXT" && Encoding.ASCII.GetString(r1.Octets) == "A.TXT contenu" && await Etat(a) == "2|||1|1||",
                "le fichier construit arrive chez le partenaire, octets identiques, et passe « envoye » ; un fichier d'avant la mise en service, d'un echange non regle, annule, en erreur ou deja envoye ne part pas");
            Exiger((await Deposer()).Deposes.Count == 0 && Recus("A.TXT") == 1 && !Directory.EnumerateFiles(depot + TransportFichiers.SuffixePrets).Any(), "second passage : rien ne repart, meme si le partenaire a deja vide son dossier");

            // --- 2. Deux serveurs a la fois.
            for (var i = 0; i < 12; i++) await Fichier($"PAR{i:00}.TXT");
            var ensemble = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Deposer())));
            partenaire.Prendre();
            Exiger(ensemble.Sum(e => e.Deposes.Count) == 12 && ensemble.All(e => e.Erreurs.Count == 0) && Enumerable.Range(0, 12).All(i => Recus($"PAR{i:00}.TXT") == 1)
                   && Convert.ToInt32(await B.Scalaire(commune.Connexion, "SELECT MAX(Essai) FROM edi.Transport")) == 1, "quatre serveurs deposent ensemble 12 fichiers : chacun arrive une fois");

            // --- 3. La reprise apres une coupure, a chaque endroit ou elle peut tomber.
            var prets = depot + TransportFichiers.SuffixePrets;
            var c1 = await Fichier("COUPE1.TXT");
            File.WriteAllText(Path.Combine(prets, "COUPE1.TXT"), "COU");   // coupe pendant l'ecriture : rien n'est inscrit
            await Deposer();
            partenaire.Prendre();
            var c2 = await Fichier("COUPE2.TXT");
            async Task Reserver(int id, string nom) => await B.Sql(commune.Connexion, "INSERT INTO edi.Transport (IdFichier, Empreinte, Dossier, Essai, ReserveLe) SELECT Id, HASHBYTES('SHA2_256', Contenu), @d, 1, @le FROM edi.FichierSortant WHERE Id = @id", ("@d", depot), ("@le", le), ("@id", id));
            await Reserver(c2, "COUPE2.TXT");
            File.WriteAllText(Path.Combine(prets, "COUPE2.TXT"), "COUPE2.TXT contenu");   // coupe entre l'inscription et le depot : le fichier est encore a cote
            await Deposer();
            partenaire.Prendre();
            var c3 = await Fichier("COUPE3.TXT");
            await Reserver(c3, "COUPE3.TXT");
            partenaire.Recus.Add(("COUPE3.TXT", Encoding.ASCII.GetBytes("COUPE3.TXT contenu")));   // coupe apres le depot, le partenaire a deja tout pris
            await Deposer();
            partenaire.Prendre();
            Exiger(new[] { "COUPE1.TXT", "COUPE2.TXT", "COUPE3.TXT" }.All(n => Recus(n) == 1 && partenaire.Recus.Single(r => r.Nom == n).Octets.SequenceEqual(Encoding.ASCII.GetBytes(n + " contenu")))
                   && await Etat(c1) == "2|||1|1||" && await Etat(c2) == "2|||1|1||" && await Etat(c3) == "2|||1|1||",
                "reprise apres coupure (pendant l'ecriture, avant le depot, apres le depot) : chaque fichier arrive une fois, entier, et finit « envoye »");

            // --- 4. Un dossier injoignable, un nom deja la, un nom qui sort du dossier : une erreur, le suivant part ; puis la reprise.
            var perdu = await Fichier("PERDU.TXT", "BODACC_A");
            var sain = await Fichier("SAIN.TXT");
            var coupe = Reglages() with { Partenaires = [new("BODACC_A", Path.Combine(tmp, "absent")), new("BDF_RCS", depot)] };
            var panne = await Deposer(coupe);
            Exiger(panne.Deposes.SequenceEqual(["SAIN.TXT"]) && panne.Erreurs.Single().Contains("introuvable") && !Directory.Exists(Path.Combine(tmp, "absent")) && await Etat(perdu) == "1||||0||",
                "dossier du partenaire injoignable : le fichier attend avec son erreur, le dossier n'est pas cree sur ce poste, le fichier suivant part");
            Exiger((await Deposer()).Deposes.SequenceEqual(["PERDU.TXT"]), "le dossier revenu, le fichier part au passage suivant");
            partenaire.Prendre();
            File.WriteAllText(Path.Combine(depot, "DOUBLE.TXT"), "un autre");
            await Fichier("DOUBLE.TXT");
            await Fichier(@"..\sorti.txt");
            var genes = await Deposer();
            Exiger(genes.Deposes.Count == 0 && genes.Erreurs.Count == 2 && File.ReadAllText(Path.Combine(depot, "DOUBLE.TXT")) == "un autre" && !File.Exists(Path.Combine(tmp, "sorti.txt")),
                "un fichier du meme nom attend deja, ou un nom qui sort du dossier : refuse avec sa raison, rien n'est ecrase");
            await B.Sql(commune.Connexion, @"DELETE FROM edi.FichierSortant WHERE Nom IN ('DOUBLE.TXT', '..\sorti.txt')");
            File.Delete(Path.Combine(depot, "DOUBLE.TXT"));

            // --- 5. Les accuses : positif, negatif, inconnu, illisible ; un negatif apres un positif ne change rien.
            partenaire.Accuser("A.TXT", "BDF_RCS", true);
            Exiger((await Lire()).Count == 0 && await Etat(a) == "3|FB29||1|1|True|IDT001" && Directory.GetFiles(Path.Combine(accuses, TransportFichiers.DossierTraites)).Length == 1 && Directory.GetFiles(accuses).Length == 0,
                "accuse positif : le fichier est « envoye, confirme », avec le partenaire et le numero du transport (EdiSortant.ResultatEnvoi de RIG v2) ; l'accuse est range");
            partenaire.Accuser("A.TXT", "BDF_RCS", false);
            await Lire();
            Exiger(await Etat(a) == "3|FB29||1|1|True|IDT001", "un accuse negatif arrive apres le positif : rien ne change, rien ne repart");
            partenaire.Accuser("SAIN.TXT", "BDF_RCS", false);
            await Lire();
            var refuse = await Etat(sain);
            Exiger(refuse.StartsWith("8|FB29|", StringComparison.Ordinal) && (await Deposer()).Deposes.Count == 0 && Recus("SAIN.TXT") == 1, "accuse negatif : « en erreur » ; avec un seul essai regle, rien ne repart");
            Exiger((await Deposer(Reglages(2))).Deposes.SequenceEqual(["SAIN.TXT"]) && (await Deposer(Reglages(2))).Deposes.Count == 0, "avec deux essais regles, il repart une fois, et une seule");
            partenaire.Prendre();
            partenaire.Accuser("SAIN.TXT", "BDF_RCS", true);
            await Lire();
            Exiger(Recus("SAIN.TXT") == 2 && (await Etat(sain)).StartsWith("3|FB29||2|1|True|", StringComparison.Ordinal), "son second accuse est positif : confirme, deux essais comptes");
            partenaire.Accuser("INCONNU.TXT", "BDF_RCS", true);
            partenaire.Accuser("", "", true, "n'importe quoi");
            partenaire.Accuser("", "", true, "NomFichier=PAR00.TXT;CodeEdi=BDF_RCS;Infos=FB29;Id=X;Resultat=2");
            var rejets = await Lire();
            Exiger(rejets.Count == 3 && Directory.GetFiles(Path.Combine(accuses, TransportFichiers.DossierRejetes)).Length == 3, "accuse d'un fichier inconnu, illisible, ou sans resultat clair : range a part avec sa raison, aucun fichier n'est touche");

            // --- 6. Sans accuse : signale apres le delai, jamais renvoye.
            await using (var cn = await b.OuvrirAsync())
                Exiger((await TransportFichiers.SansAccuseAsync(cn, Reglages(), le.AddHours(23), default)).Count == 0 && (await TransportFichiers.SansAccuseAsync(cn, Reglages(), le.AddHours(25), default)).Count == 16
                       && (await Deposer()).Deposes.Count == 0, "16 fichiers sans accuse : signales passe 24 heures, pas avant ; aucun n'est renvoye");

            // --- 7. Les annonces BODACC : leur confirmation lit cet accuse (LecteurAccusesTransport), et leur etat reste a elle.
            var zip = await Fichier("BODACC.ZIP", "BODACC_A", 2);
            await B.Sql(commune.Connexion, "INSERT INTO edi.BodaccTransmission (IdFichier, Empreinte, NombreFlux) SELECT Id, HASHBYTES('SHA2_256', Contenu), 1 FROM edi.FichierSortant WHERE Id = @id", ("@id", zip));
            Exiger((await Deposer()).Deposes.Count == 0, "une annonce pas encore inscrite « deposee » par son echange ne part pas");
            await B.Sql(commune.Connexion, "UPDATE edi.BodaccTransmission SET DeposeLe = @le WHERE IdFichier = @id", ("@id", zip), ("@le", le));
            Exiger((await Deposer()).Deposes.SequenceEqual(["BODACC.ZIP"]), "deposee, elle part");
            partenaire.Prendre();
            var lecteur = new LecteurAccusesTransport(b);
            var avant = await lecteur.LireAsync(zip, default);
            partenaire.Accuser("BODACC.ZIP", "BODACC_A", true);
            await Lire();
            var retour = await lecteur.LireAsync(zip, default);
            Exiger(avant is null && retour is { Resultat: true, CodeEdi: "BODACC_A", Nom: "BODACC.ZIP", InfosEnvoi: "FB29" } && retour.Sha256 == Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("BODACC.ZIP contenu"))) && (await Etat(zip)).StartsWith("2|", StringComparison.Ordinal),
                "l'accuse d'une annonce est rendu a sa confirmation (empreinte, partenaire, numero, date) ; l'etat du fichier lui est laisse");

            // --- 8. Le traitement planifie, eteint puis allume.
            var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { InitialCatalog = "" };
            await B.Sql(commune.Connexion, "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) SELECT v, v, @s, v, 'x' + v, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME() FROM (VALUES ('3801'), ('6901')) AS g(v);", ("@s", serveur.DataSource));
            var horloge = new BancBanqueDeFrance.Horloge { Utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(le, DateTimeKind.Unspecified), TimeZoneInfo.Local) };
            EnvoiParTransport Service(IConfiguration c) => new(new CatalogueGreffes(b, c), b, new JournalErreurs(b, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, horloge);
            (string, string?)[] cles = [(CatalogueGreffes.CleAuthentification, serveur.ConnectionString), (ReglagesTransport.CleDepots + ":BDF_RCS", depot), (ReglagesTransport.CleAccuses, accuses), Jour];
            await Fichier("SERVICE.TXT");
            var (eteint, allume) = (Service(Config(cles)), Service(Config([.. cles, Actif])));
            var fiches = (await new CatalogueGreffes(b, Config(cles)).ListerAsync()).ToDictionary(f => f.Code);
            Exiger((await eteint.ChargesDuesAsync(fiches["3801"], horloge.Utc, default)).Count == 0 && (await allume.ChargesDuesAsync(fiches["6901"], horloge.Utc, default)).Count == 0
                   && (await allume.ChargesDuesAsync(fiches["3801"], horloge.Utc, default)).SequenceEqual([EnvoiParTransport.ChargeDeposer]), "le traitement : rien n'est du eteint ; allume, le depot est du une fois, pas une fois par greffe");
            await eteint.TraiterAsync(new ElementFile(1, EnvoiParTransport.NomTraitement, "3801", EnvoiParTransport.ChargeDeposer, 0), default);
            var rien = Directory.GetFiles(depot).Length == 0;
            await allume.TraiterAsync(new ElementFile(1, EnvoiParTransport.NomTraitement, "3801", EnvoiParTransport.ChargeDeposer, 0), default);
            Exiger(rien && File.Exists(Path.Combine(depot, "SERVICE.TXT")), "le traitement eteint ne depose rien meme si on l'appelle ; allume, il depose");
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }
}
