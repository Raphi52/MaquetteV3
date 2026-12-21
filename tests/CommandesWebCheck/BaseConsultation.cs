using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// Même session, serveur et bases jetables que le parcours réel. Seul le transport vers
// les deux fournisseurs nationaux est remplacé. Aucun appel réseau, même en cas d'erreur.
internal static class BancConsultation
{
    private const string Greffe = "9360", Compte = "banc.consultation", Siren = "418500005";

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Verifier(bool ok, string detail) => exiger(ok, "consultation nationale : " + detail);
        await using var commune = await BaseJetable.CreerAsync("ConsultationCommune");
        await using var greffe = await BaseJetable.CreerAsync("ConsultationGreffe");
        foreach (var b in new[] { commune, greffe })
            await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));

        async Task Sql(string sql, bool catalogue = false)
        {
            await using var cn = new SqlConnection(catalogue ? commune.Connexion : greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            cmd.Parameters.AddWithValue("@g", Greffe);
            cmd.Parameters.AddWithValue("@compte", Compte);
            cmd.Parameters.AddWithValue("@serveur", cn.DataSource);
            cmd.Parameters.AddWithValue("@base", greffe.Nom);
            await cmd.ExecuteNonQueryAsync();
        }
        await Sql("""
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@g, 'Consultation', @serveur, 'RIG_BANC_9360', @base, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, true);
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'CWB', 'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_CWB', 'Consultation');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 9360, @compte, 'TEST', 'Banc', 'TST', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_CWB' FROM soc.Compte WHERE CompteWindows = @compte;
            INSERT INTO soc.Fonction (Code,Libelle,TypeV2) VALUES ('PROC_COMMANDES_WEB','Commandes web','V3');
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int PRIMARY KEY, DMND_NUM_DEMANDE varchar(11), DMND_NUM_INDICATIF varchar(14));
            
            INSERT INTO ref.Greffe (Code, Ville, LibelleEcran, Etat) VALUES ('9361', 'Autre', 'Autre', '1'), ('9999', 'Essai', 'Essai', '0');
            
            -- Le greffe nouveau d'une fusion doit exister (ref.AncienCodeGreffe.NouveauCode -> ref.Greffe, REF-001) : inactif, hors des listes.
            INSERT INTO ref.Greffe (Code, Etat) SELECT @g, '0' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = @g);
            INSERT INTO ref.AncienCodeGreffe (AncienCode, NouveauCode) VALUES ('9359', @g);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int PRIMARY KEY, CMDWB_REFERENCE_COMMANDE varchar(100),
                CMDWB_CODE_GREFFE varchar(4) NOT NULL,
                CMDWB_NUMERO_SUIVI varchar(100), CMDWB_SIREN varchar(9), CMDWB_ETAT char(1), CMDWB_FLUX varbinary(max),
                CMDWB_ORIGINE varchar(3), CMDWB_DATE_COMMANDE datetime, CMDWB_FAMILLE tinyint, CMDWB_TYPE_PRODUIT varchar(10),
                CMDWB_DENOMINATION varchar(255), CMDWB_NOM_REQUERANT varchar(255), CMDWB_MOTIF varchar(500),
                CMDWB_DATE_TRAITEMENT datetime, CMDWB_ID_DMND int, CMDWB_DATE_MODIFICATION datetime);
            INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_CODE_GREFFE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_SIREN, CMDWB_ETAT,
                CMDWB_ORIGINE, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_DENOMINATION, CMDWB_DATE_MODIFICATION)
            VALUES (7, @g, 'TEST-7', 'S7', '418500005', 'A', 'IG', GETDATE(), 2, 'ET-CP', 'TEST', GETDATE()),
                   (8, @g, 'TEST-8', 'S8', NULL, 'A', 'IG', GETDATE(), 2, 'ET-CP', 'SANS SIREN', GETDATE());
            UPDATE v2.COMMANDE_WEB SET CMDWB_FLUX = CONVERT(varbinary(max),
              '<documentParIdentifiantCommande><coordonneesLivraison><adresseLigne1>TEST</adresseLigne1></coordonneesLivraison><document><identifiantDocument><codeGreffe>9360</codeGreffe></identifiantDocument></document></documentParIdentifiantCommande>');
            """);

        var auth = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        auth.Remove("Data Source");
        var sources = new Sources();
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = auth.ConnectionString;
            s.Configuration["Infogreffe:Url"] = "https://test.invalid/kbis";
            s.Configuration["Infogreffe:CodeAbonne"] = "test";
            s.Configuration["Infogreffe:MotDePasse"] = "fictif";
            s.Configuration["InpiRne:UrlLogin"] = "https://test.invalid/login";
            s.Configuration["InpiRne:UrlSynthese"] = "https://test.invalid/rne/{0}";
            s.Configuration["InpiRne:Utilisateur"] = "test";
            s.Configuration["InpiRne:MotDePasse"] = "fictif";
            s.Services.PostConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = sources));
        });
        await app.StartAsync();
        var origine = Environment.GetEnvironmentVariable(ClientServeur.VariableCompte);
        ClientServeur client;
        try
        {
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Compte);
            client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler());
        }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, origine); }
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            Task<VueCommandesWeb> Choisir(int id)
                => EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", JsonSerializer.SerializeToElement(id));
            Task<DocumentFiche> Lire(string source, int id = 7, string g = Greffe)
                => EcranCommandesWeb.ConsulterAsync(client, g, vue.Session, id, source);

            var ouverte = await Choisir(7);
            Verifier(ouverte.Panneau is { Id: 7, SirenConsultation: "418 500 005" }, "SIREN de la commande de test avant le clic");
            const string accorder = "INSERT soc.RoleFonction (Role,Fonction) VALUES ('BANC_CWB','PROC_COMMANDES_WEB')";
            const string retirer = "DELETE FROM soc.RoleFonction WHERE Role='BANC_CWB' AND Fonction='PROC_COMMANDES_WEB'";
            using var http = app.GetTestClient();
            var demande = new ConsultationCommandeWeb(7, "TEST-7", "S7", "A", Siren, ConsultationCommandeWeb.Kbis);
            async Task<HttpStatusCode> Poster(ConsultationCommandeWeb d, string g = Greffe)
            {
                using var rep = await http.PostAsJsonAsync(RoutesEcransMain.Pour(ConsultationCommandeWeb.Route, g), d);
                return rep.StatusCode;
            }
            async Task RefusSansAppel(string cause, HttpStatusCode attendu = HttpStatusCode.Forbidden)
            {
                var avant = sources.Appels;
                var extrait = await Poster(demande);
                var synthese = await Poster(demande with { Source = ConsultationCommandeWeb.Rne });
                Verifier(extrait == attendu && synthese == attendu && sources.Appels == avant,
                    $"{cause} : Kbis {(int)extrait}, RNE {(int)synthese}, appels nationaux = {sources.Appels - avant}");
            }
            http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, "test.absent");
            Verifier(await Poster(demande) is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, "agent inconnu refusé");
            http.DefaultRequestHeaders.Remove(RoutesIdentite.EnTeteCompte);
            http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Compte);
            await RefusSansAppel("agent admis sans PROC_COMMANDES_WEB");
            await Sql(accorder);
            var connexions = sources.Login;
            var lectures = sources.Get;
            sources.RefuserPremierJeton = true;
            var kbis = await Lire(ConsultationCommandeWeb.Kbis);
            var rne = await Lire(ConsultationCommandeWeb.Rne);
            Verifier(kbis is { Type: "application/pdf", Pages.Length: 1 } && kbis.Pages[0].SequenceEqual(Sources.Extrait),
                $"extrait Infogreffe au SIREN de la commande, contenu exact {kbis.Motif}");
            Verifier(rne is { Type: "application/pdf", Pages.Length: 1 } && rne.Pages[0].SequenceEqual(Sources.Synthese),
                $"synthèse INPI distincte, contenu exact {rne.Motif}");
            Verifier(sources.Login == connexions + 2 && sources.Get == lectures + 2, "jeton renouvelé une fois sur 401");

            await Sql(retirer);
            await RefusSansAppel("droit retiré après ouverture");
            await Sql(accorder);
            await Sql("UPDATE soc.Compte SET CodeGreffe='9361' WHERE CompteWindows=@compte");
            await RefusSansAppel("agent affecté à un autre greffe");
            await Sql("UPDATE soc.Compte SET CodeGreffe=@g WHERE CompteWindows=@compte");
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_CODE_GREFFE='9361' WHERE CMDWB_ID_CMDWB=7");
            await RefusSansAppel("ligne d’un autre greffe malgré le flux local", HttpStatusCode.NotFound);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_CODE_GREFFE=@g WHERE CMDWB_ID_CMDWB=7");

            var nombre = sources.Appels;
            Verifier((await Lire(ConsultationCommandeWeb.Kbis, 8)).Pages.Length == 0, "une autre ligne ne peut pas être interrogée");
            Verifier((await Lire(ConsultationCommandeWeb.Rne, g: "9361")).Pages.Length == 0, "changement de greffe refusé");
            Verifier((await Choisir(8)).Panneau is { SirenConsultation: "" }, "le SIREN disparaît en changeant de commande");
            Verifier((await Lire(ConsultationCommandeWeb.Kbis, 8)).Motif?.Contains("aucun SIREN") == true, "SIREN absent");
            await Choisir(7);

            Verifier(await Poster(demande, "9361") is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, "greffe inconnu refusé");
            Verifier(await Poster(demande with { Id = 9 }) == HttpStatusCode.NotFound, "commande absente");
            Verifier(await Poster(demande with { Source = "Kbis" }) == HttpStatusCode.BadRequest, "aucun Kbis local");
            foreach (var fausse in new[] { demande with { Etat = "V" }, demande with { Reference = "TEST-8" },
                         demande with { Siren = "418500006" }, demande with { NumeroSuivi = "S8" } })
                Verifier(await Poster(fausse) == HttpStatusCode.Conflict, "identité, état et SIREN relus en base");
            Verifier(sources.Appels == nombre, "aucune requête nationale pour les refus");
            Task Destinataire(string code) => Sql($"""
                UPDATE v2.COMMANDE_WEB SET CMDWB_FLUX = CONVERT(varbinary(max),
                '<documentParIdentifiantCommande><document><identifiantDocument><codeGreffe>{code}</codeGreffe></identifiantDocument></document></documentParIdentifiantCommande>') WHERE CMDWB_ID_CMDWB = 7;
                """);
            await Destinataire("9361");
            await RefusSansAppel("flux destiné à un autre greffe");
            await Destinataire("4242");
            await RefusSansAppel("greffe du flux inconnu du référentiel");
            await Destinataire("9999");
            await RefusSansAppel("greffe d’essai différent");
            await Destinataire("9359");
            Verifier((await Lire(ConsultationCommandeWeb.Kbis)).Pages.Length == 1, "ancien code fusionné dans ce greffe");
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_FLUX = 0x3C WHERE CMDWB_ID_CMDWB = 7");
            await RefusSansAppel("flux illisible");
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_FLUX = NULL WHERE CMDWB_ID_CMDWB = 7");
            sources.Pendant = () => Sql(retirer);
            nombre = sources.Appels;
            Verifier(await Poster(demande with { Source = ConsultationCommandeWeb.Rne }) == HttpStatusCode.Forbidden
                && sources.Appels == nombre + 1, "droit retiré pendant la connexion INPI : aucun téléchargement");
            await Sql(accorder);
            Verifier(await Poster(demande) == HttpStatusCode.Forbidden, "droit retiré pendant le téléchargement : aucun PDF remis");
            await Sql(accorder);
            sources.Pendant = null;
            sources.Panne = true;
            Verifier(await Lire(ConsultationCommandeWeb.Kbis) is { Pages.Length: 0, Motif: { } e } && e.Contains("Infogreffe indisponible"),
                "indisponibilité sans document de substitution");
            sources.Panne = false;
            sources.Illisible = true;
            Verifier((await Lire(ConsultationCommandeWeb.Rne)).Pages.Length == 0, "HTML refusé au lieu d’un PDF");
            sources.Illisible = false;
            sources.Pendant = () => Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT = 'T' WHERE CMDWB_ID_CMDWB = 7");
            Verifier((await Lire(ConsultationCommandeWeb.Kbis)).Motif?.Contains("changé") == true, "état modifié pendant le téléchargement");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }
    }

    private sealed class Sources : HttpMessageHandler
    {
        public static readonly byte[] Extrait = Encoding.ASCII.GetBytes("%PDF-TEST KBIS " + Siren);
        public static readonly byte[] Synthese = Encoding.ASCII.GetBytes("%PDF-TEST RNE " + Siren);
        public int Appels, Login, Get;
        public bool Panne, Illisible, RefuserPremierJeton;
        public Func<Task>? Pendant;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Appels++;
            if (Panne) return new(HttpStatusCode.ServiceUnavailable);
            if (Pendant is not null) await Pendant();
            var url = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Post && url == "/kbis")
            {
                var xml = XDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
                XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
                XNamespace service = "greffe.webserv.experian.com";
                var n = xml.Element(soap + "Envelope")?.Element(soap + "Body")?.Element(service + "in3");
                if (req.Content.Headers.ContentType?.MediaType == "text/xml" && req.Headers.GetValues("SOAPAction").Single() == "\"\""
                    && n?.Element("siren")?.Value == Siren && n.Element("motif")?.Value == "1"
                    && n.Element("code_abonne")?.Value == "test" && n.Element("mot_passe")?.Value == "fictif")
                    return new(HttpStatusCode.OK) { Content = new StringContent($"<r><extraitPDFBase64>{Convert.ToBase64String(Extrait)}</extraitPDFBase64></r>") };
            }
            if (req.Method == HttpMethod.Post && url == "/login")
            {
                var corps = await req.Content!.ReadFromJsonAsync<JsonElement>(ct);
                if (corps.GetProperty("username").GetString() == "test" && corps.GetProperty("password").GetString() == "fictif")
                    return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { token = "test" + ++Login }) };
            }
            if (req.Method == HttpMethod.Get && url == "/rne/" + Siren && req.Headers.Authorization?.ToString() == "Bearer test" + Login)
            {
                Get++;
                if (RefuserPremierJeton)
                {
                    RefuserPremierJeton = false;
                    return new(HttpStatusCode.Unauthorized);
                }
                return new(HttpStatusCode.OK) { Content = Illisible ? new StringContent("<html/>") : new ByteArrayContent(Synthese) };
            }
            throw new InvalidOperationException("Requête hors du format attendu.");
        }
    }
}
