using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// LE COFFRE-FORT OÙ LES MANDATAIRES DÉPOSENT (lot 31 du plan-9ec7f16d, CoffreMandataires.cs) : « EchangesCheck --coffre ». Une doublure locale du service d'Infogreffe répond à la V3 et au
// code de RIG v2 compilé tel quel (OracleV2/OracleCoffre.proj) : mêmes appels octet par octet, mêmes zips. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV, les documents présentés sont vingt vrais
// dépôts tirés au sort (leur description ; les pièces sont fabriquées). Aucun appel à Infogreffe.
internal static partial class BancDemat
{
    private sealed class DoublureCoffre : IDisposable
    {
        private const string Espace = "http://www.tibco.com/schemas/sesext-cfes-ws/Ressources/Schemas/Webservice/AccesCoffre/cfes_ws_acces_coffre.xsd";
        private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/", Ns = Espace;
        private HttpListener ecoute = new();
        public readonly List<XElement> Documents = [];
        public readonly HashSet<string> Lus = [];
        public readonly ConcurrentQueue<string> Appels = new();
        public bool Lent, CoupeApresLecture;
        public string? Etat;
        public int Code = 200, Seconde;
        private List<XElement> choisis = [];
        public string Adresse { get; }

        public DoublureCoffre()
        {
            for (var port = 21900; ; port++)
            {
                // Un écouteur dont le port était pris est fermé pour de bon : le suivant en prend un neuf.
                ecoute = new();
                try { ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}/coffre"; break; }
                catch (HttpListenerException) when (port < 22000) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { } } });
        }

        // Une seule fabrication par document : un zip porte l'heure de sa création.
        private readonly Dictionary<string, byte[]> contenus = [];
        private byte[] Contenu(XElement d) => contenus.TryGetValue(d.Element("docId")!.Value, out var c) ? c : contenus[d.Element("docId")!.Value] = d.Element("nom")!.Value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? FicheDepot("RAPPORT.pdf", "DERMP", "77", d.Elements("metadonnee").First(m => m.Element("codeMetadonnees")!.Value == "NUM_SIREN").Element("valeurMetadonnees")!.Value) : Pdf("document " + d.Element("docId")!.Value);

        private void Repondre(HttpListenerContext c)
        {
            using var lire = new StreamReader(c.Request.InputStream, Encoding.UTF8);
            var corps = lire.ReadToEnd();
            Appels.Enqueue(c.Request.Headers["SOAPAction"] + " " + c.Request.ContentType + "\n" + corps);
            var demande = XDocument.Parse(corps).Descendants(Soap + "Body").Single().Elements().Single();
            var affaireDemandee = (string?)demande.Element(Ns + "numeroAffaire");
            var operation = demande.Name.LocalName[..^"Request".Length];
            var etat = Etat ?? "OK";
            var reponse = new XElement(Ns + (operation + "Response"), new XElement("dateReponse", $"2026-02-17T20:31:{Seconde:00}+01:00"), new XElement("codeEtatTraitement", etat), new XElement("libelleEtatTraitement", "essai"));
            byte[]? joint = null;
            if (operation.EndsWith("Liste"))
            {
                Seconde = (Seconde + 1) % 60;
                var affaire = affaireDemandee;
                choisis = [.. Documents.Where(d => (!operation.Contains("NonLu") || !Lus.Contains(d.Element("docId")!.Value)) && (affaire is null || Affaire(d) == affaire))];
                if (choisis.Count > 0) reponse.Add(new XElement("identifiantListeTelechargement", "liste-1"), new XElement("nbDocuments", choisis.Count), new XElement("listeDocuments", choisis.Select(d => new XElement("document", d.Elements()))));
            }
            else if (operation != "repriseTelechargementLent" && Lent)
            {
                reponse.Element("codeEtatTraitement")!.Value = "OK_TELECHARGEMENT_LENT";
                reponse.Add(new XElement("identifiantTelechargementLent", "lent-1"));
                joint = Zip();
            }
            else
            {
                if (operation != "repriseTelechargementLent") reponse.Add(new XElement("nbDocuments", choisis.Count));
                foreach (var d in choisis) Lus.Add(d.Element("docId")!.Value);
                joint = Zip([.. choisis.SelectMany(d => new[]
                {
                    ($"{d.Element("docId")!.Value}{Path.GetExtension(d.Element("nom")!.Value)}", Contenu(d)),
                    ($"{Path.GetFileNameWithoutExtension(d.Element("nom")!.Value)}_{d.Element("docId")!.Value}_description.xml", Xml(new XElement("descriptionTelechargement", new XElement("document",
                        new XElement("nomDocumentZip", $"{d.Element("docId")!.Value}{Path.GetExtension(d.Element("nom")!.Value)}"), new XElement("nomDocumentReel", d.Element("nom")!.Value)))))
                })]);
                if (CoupeApresLecture) { CoupeApresLecture = false; c.Response.Abort(); return; }
            }
            foreach (var e in reponse.Descendants()) e.Name = Ns + e.Name.LocalName;
            var xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>" + new XElement(Soap + "Envelope", new XElement(Soap + "Body", reponse)).ToString(SaveOptions.DisableFormatting));
            c.Response.StatusCode = Code;
            using var sortie = new MemoryStream();
            if (joint is null) { c.Response.ContentType = "text/xml; charset=utf-8"; sortie.Write(xml); }
            else
            {
                c.Response.ContentType = "multipart/related; type=\"text/xml\"; boundary=\"limite-essai\"";
                void T(string t) => sortie.Write(Encoding.ASCII.GetBytes(t));
                T("--limite-essai\r\nContent-Type: text/xml; charset=utf-8\r\n\r\n"); sortie.Write(xml);
                T("\r\n--limite-essai\r\nContent-Type: application/zip\r\nContent-Transfer-Encoding: binary\r\n\r\n"); sortie.Write(joint); T("\r\n--limite-essai--\r\n");
            }
            c.Response.OutputStream.Write(sortie.ToArray());
            c.Response.Close();
        }

        public static string? Affaire(XElement d) => d.Elements("metadonnee").FirstOrDefault(m => m.Element("codeMetadonnees")!.Value == "NUMERO_AFF")?.Element("valeurMetadonnees")!.Value;
        public List<string> Vider() { var a = Appels.ToList(); Appels.Clear(); return a; }
        public void Dispose() => ecoute.Close();
    }

    public static async Task CoffreAsync(string racine, string sourcesV2, Action<bool, string> dire)
    {
        void exiger(bool ok, string quoi) => dire(ok, "coffre-fort des mandataires, " + quoi);
        await using var commune = await BaseJetable.CreerAsync("CoffreEdi");
        await using var greffe = await BaseJetable.CreerAsync("CoffreGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Jouer(cn, "IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2'); IF OBJECT_ID('v2.DEMAT_CFEC_AJMJ') IS NULL CREATE TABLE v2.DEMAT_CFEC_AJMJ (CFECAJ_ID_CFECAJ int IDENTITY PRIMARY KEY, CFECAJ_ID_DOC_COFFRE varchar(50));");
        var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var instance = serveur.DataSource;
        serveur.Remove("Data Source");
        await Jouer(edi, $"INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES ('{Greffe}', 'Essai', '{instance}', 'X', '{greffe.Nom}', SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());");
        using var doublure = new DoublureCoffre();
        var baseCommune = new BaseRig(edi);
        CoffreMandataires Service(params (string Cle, string? Valeur)[] plus)
        {
            var c = new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString), .. plus.Select(p => KeyValuePair.Create(p.Cle, p.Valeur))]).Build();
            return new(new CatalogueGreffes(baseCommune, c), baseCommune, new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c);
        }
        var catalogue = new CatalogueGreffes(baseCommune, new ConfigurationBuilder().Build());
        var fiche = (await catalogue.LireAsync(Greffe))!;
        var service = Service((CoffreMandataires.CleGreffes, Greffe), (CoffreMandataires.CleAdresse, doublure.Adresse), (CoffreMandataires.CleCoffre(Greffe), "Coffre-ESSAI"));
        Task Traiter(string charge, CoffreMandataires? s = null) => (s ?? service).TraiterAsync(new ElementFile(1, CoffreMandataires.NomTraitement, Greffe, charge, 0), default);
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        Task<int> Flux() => N(edi, "edi.FluxEntrant WHERE CodeEdi = 'AJMJ'");
        Task<int> Erreurs() => N(edi, "soc.ErreurTechnique");

        // --- Quand appeler.
        var jour = new DateTime(2026, 2, 17, 5, 0, 0, DateTimeKind.Utc);
        async Task<string> Dues(CoffreMandataires s, double heures) => string.Join(",", await s.ChargesDuesAsync(fiche, jour.AddHours(heures), default));
        await Traiter(CoffreMandataires.NonLus, Service());
        exiger(await Dues(Service(), 5) == "" && doublure.Appels.IsEmpty, "éteint par défaut : rien n'est dû, rien n'est appelé");
        exiger((await Dues(service, 0), await Dues(service, 0.5), await Dues(service, 1.1), await Dues(service, 2.2), await Dues(service, 25.5)) == ("non-lus", "", "verifier,non-lus", "non-lus", "verifier,non-lus"),
            "les non lus toutes les heures, la vérification une fois par jour dès 7 h");

        // --- Lire, et ne rien perdre.
        XElement Doc(string id, string nom, string affaire) { var d = DocumentCoffre(id, nom); d.Elements("metadonnee").Single(m => m.Element("codeMetadonnees")!.Value == "NUMERO_AFF").Element("valeurMetadonnees")!.Value = affaire; return d; }
        await Traiter(CoffreMandataires.NonLus);
        exiger(doublure.Vider().Count == 1 && await Flux() == 0 && await Erreurs() == 0, "coffre vide : un seul appel, rien de reçu, aucune erreur");
        doublure.Documents.AddRange([Doc("101", "RAPPORT.zip", "2026RJ0001"), Doc("102", "SEUL.pdf", "2026RJ0002")]);
        await Traiter(CoffreMandataires.NonLus);
        exiger(await Flux() == 2 && await N(edi, "edi.FichierEntrant WHERE CodeEdi = 'AJMJ' AND Nom = '3801_20260217_203101.zip' AND Etat = 2") == 1 && await Erreurs() == 0, "deux documents non lus : reçus sous le nom que RIG v2 donne au fichier");
        doublure.Vider();
        await Traiter(CoffreMandataires.NonLus);
        await Traiter(CoffreMandataires.Verifier);
        exiger(await Flux() == 2 && doublure.Vider().Count == 2, "second passage et vérification : tout est connu, rien n'est repris");
        doublure.Documents.Add(Doc("103", "PERDU.pdf", "2026RJ0003"));
        doublure.CoupeApresLecture = true;
        await Traiter(CoffreMandataires.NonLus);
        var apresCoupure = (await Flux(), await Erreurs());
        await Traiter(CoffreMandataires.NonLus);
        exiger(apresCoupure == (2, 1) && await Flux() == 2, "coupure pendant le téléchargement : dite au journal ; Infogreffe tient le document pour lu, il ne revient pas dans les non lus");
        await Traiter(CoffreMandataires.Verifier);
        exiger(await Flux() == 3 && await N(edi, "edi.PieceJointeEntrant WHERE Nom = '103.pdf'") == 1, "la vérification le rattrape");
        await Jouer(cn, "INSERT INTO v2.DEMAT_CFEC_AJMJ (CFECAJ_ID_DOC_COFFRE) VALUES ('104')");
        doublure.Documents.Add(Doc("104", "VU.pdf", "2026RJ0004"));
        await Traiter(CoffreMandataires.Verifier);
        exiger(await Flux() == 3, "jumeau : un document que RIG v2 avait déjà intégré n'est pas repris");
        doublure.Documents.Add(Doc("105", "LENT.pdf", "2026RJ0005"));
        foreach (var id in new[] { "101", "102", "103", "104" }) doublure.Lus.Add(id);
        doublure.Lent = true;
        await Traiter(CoffreMandataires.NonLus);
        exiger(await Flux() == 4, "téléchargement en deux temps : le document est pris au second");
        doublure.Lent = false;
        var avant = await Erreurs();
        doublure.Etat = "KO";
        await Traiter(CoffreMandataires.NonLus);
        (doublure.Etat, doublure.Code) = (null, 500);
        await Traiter(CoffreMandataires.NonLus);
        doublure.Code = 200;
        await Traiter(CoffreMandataires.NonLus, Service((CoffreMandataires.CleGreffes, Greffe), (CoffreMandataires.CleAdresse, "http://example.org/coffre"), (CoffreMandataires.CleCoffre(Greffe), "x")));
        exiger(await Erreurs() == avant + 3 && await Flux() == 4, "refus du service, panne, adresse en clair : dits au journal, rien de reçu");

        // --- Le même coffre lu par le code de RIG v2.
        var dossier = Directory.CreateTempSubdirectory("OracleCoffre-").FullName;
        var (construit, journal) = await LancerAsync("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleCoffre.proj"), "--nologo", "-v:q", $"-p:OutputPath={dossier}{Path.DirectorySeparatorChar}", $"-p:SourcesV2={sourcesV2}");
        exiger(construit == 0, "témoin compilé depuis les sources V2 non modifiées (AjmjDocumentGreffe, client AccesCoffre, AmiSerialisation)" + (construit == 0 ? "" : " : " + journal));
        if (construit != 0) return;
        doublure.Documents.Clear();
        doublure.Lus.Clear();
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") == "RIG_DEV")
            doublure.Documents.AddRange((await Lignes(EdiDev, "SELECT TOP (20) FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI='AJMJ' AND FLUENT_CODE_GREFFE='3801' AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT=2 ORDER BY HASHBYTES('MD5', CONCAT('lot31', FLUENT_ID_FLUENT))"))
                .Select(l => new XElement("document", Lue(l["x"]!).Root!.Elements())));
        else doublure.Documents.AddRange([Doc("201", "UN.pdf", "2026RJ0001"), Doc("202", "DEUX.zip", "2026RJ0002"), Doc("203", "TROIS.pdf", "2026RJ0002")]);
        var (du, au) = (new DateTime(2026, 2, 10), new DateTime(2026, 2, 17));
        await using var baseGreffe = new SqlConnection(cn);
        await baseGreffe.OpenAsync();
        await using var baseEdi = new SqlConnection(edi);
        await baseEdi.OpenAsync();
        await Jouer(cn, $"INSERT INTO v2.DEMAT_CFEC_AJMJ (CFECAJ_ID_DOC_COFFRE) VALUES ('{doublure.Documents[0].Element("docId")!.Value}')");
        using var http = new HttpClient();
        foreach (var (mode, lent) in new[] { ("NonLus", false), ("NonLus", true), ("Verif", false) })
        {
            doublure.Lus.Clear();
            (doublure.Lent, doublure.Seconde) = (lent, 0);
            doublure.Vider();
            var sortie = Directory.CreateDirectory(Path.Combine(dossier, mode + lent)).FullName;
            var (code, dit) = await LancerAsync(Path.Combine(dossier, "OracleCoffre.exe"), doublure.Adresse, "Coffre-ESSAI", mode, "2026-02-10", "2026-02-17", sortie, doublure.Documents[0].Element("docId")!.Value);
            var (appels2, zips2) = (doublure.Vider(), Directory.GetFiles(sortie, "*.zip").OrderBy(f => int.Parse(Path.GetFileName(f).Split('-')[0])).Select(File.ReadAllBytes).ToList());
            doublure.Lus.Clear();
            doublure.Seconde = 0;
            List<(string Nom, byte[] Zip)> v3 = [];
            if (mode == "NonLus") v3.Add((await CoffreMandataires.PrendreAsync(http, doublure.Adresse, "Coffre-ESSAI", Greffe, true, du, au, null, default))!.Value);
            else foreach (var a in await CoffreMandataires.AffairesAbsentesAsync(http, doublure.Adresse, "Coffre-ESSAI", du, au, baseGreffe, baseEdi, default))
                v3.Add((await CoffreMandataires.PrendreAsync(http, doublure.Adresse, "Coffre-ESSAI", Greffe, false, du, au, a, default))!.Value);
            var appels3 = doublure.Vider();
            var titre = mode == "Verif" ? "vérification" : lent ? "non lus en deux temps" : "non lus";
            exiger(code == 0 && appels2.Count > 1 && appels2.SequenceEqual(appels3), $"{titre} : {appels2.Zip(appels3).Count(p => p.First == p.Second)} appels sur {appels2.Count} identiques octet par octet au code de RIG v2 {(code == 0 ? "" : dit)}");
            if (!appels2.SequenceEqual(appels3)) Console.WriteLine($"  RIG v2 : {appels2.ElementAtOrDefault(0)}\n  V3     : {appels3.ElementAtOrDefault(0)}");
            var egaux = zips2.Zip(v3).Count(p => MemeZip(p.First, p.Second.Zip));
            exiger(zips2.Count == v3.Count && egaux == zips2.Count, $"{titre} : {egaux} zips sur {zips2.Count} identiques ({v3.Sum(z => Documents(z.Zip))} documents ; les pièces à l'octet, la liste champ par champ)");
        }
        Directory.Delete(dossier, true);
    }

    private static int Documents(byte[] zip) { using var a = new ZipArchive(new MemoryStream(zip)); return a.Entries.Count(e => e.Name.EndsWith("_description.xml")); }

    private static Dictionary<string, byte[]> Contenus(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        return archive.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); });
    }

    // RIG v2 relit la liste avant de l'écrire : seule l'écriture d'une date peut changer.
    private static string ListeCoffre(byte[] xml) => string.Join("\n", XElement.Load(new MemoryStream(xml)).DescendantsAndSelf().Select(e => e.HasElements ? e.Name.ToString()
        : e.Name + "=" + (e.Name.LocalName.StartsWith("date") ? System.Xml.XmlConvert.ToDateTime(e.Value, System.Xml.XmlDateTimeSerializationMode.Local).ToString("o") : e.Value)));

    private static bool MemeZip(byte[] a, byte[] b)
    {
        var (x, y) = (Contenus(a), Contenus(b));
        return x.Count == y.Count && x.All(p => y.TryGetValue(p.Key, out var v) && (p.Key == "infoWebService.xml" ? ListeCoffre(p.Value) == ListeCoffre(v) : p.Value.AsSpan().SequenceEqual(v)));
    }
}
