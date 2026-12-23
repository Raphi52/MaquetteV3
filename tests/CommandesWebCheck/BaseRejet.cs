using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// ============================================================ 6. REJETER EN BASE (lot 1 du plan « Commandes web : parité complète
// avec NéoRIG à jour », plan-d8defb72, 03/12/2026). Sur des bases JETABLES et le vrai serveur en memoire : le geste Rejeter
// (Serveur/Socle/EcransMain/RejetCommandesWeb.cs) ecrit ce que NéoRIG ecrit (TraiterCommandeWebService.RejeterAsync, TraitementCommandeWeb.cs,
// CommandeWebTraitementRepository.cs, DemandeCycleDeVie.CloturerAsync), refuse ce que NéoRIG refuse au mot pres -- chaque refus avec son
// jumeau accepte, rien d'ecrit --, puis previent Infogreffe par le socle des courriels : hors production, un .eml dans la boite de depot,
// relu ici (objet, adresses, motif, requerant), rendu comme MailRejetCommandeWeb.Render ; sans boite configuree, le rejet reste ecrit et
// le message le dit. Puis le PONT (Pont/EcranCommandesWebBase.cs) : « Decider Rejeter » part au serveur, la liste est relue.
// Il faut le SQL Server de developpement : « docker compose up -d » a la racine du depot. Identifiants des jeux : 3 170 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'ecriture etait fausse :
//   - le motif VIDE (ou d'espaces) : sans NormaliserMotif pour un rejet, la commande serait rejetee sans motif ;
//   - la commande 3170402 EN ATTENTE (T) : sans EstAutorisee, elle ne se rejetterait pas ; 3170403/3170404 (V, R) : elles se
//     rejetteraient une seconde fois ;
//   - la demande 3170102 EN COURS : sans CloturerDemandeAsync, elle resterait ouverte ; 3170101 PAS en cours : sans la garde, elle serait
//     reecrite ; la demande d'un autre processus (3170106), absente (3179999), validee (3170108) ou d'etat inconnu (3170109) : le rejet
//     passerait sans les gardes de NéoRIG ;
//   - le serveur SANS boite Infogreffe : un faux « prevenu » serait affiche.
// fix-ok: banc neuf, mis au point sur trois causes mesurees du JEU (pas du code teste) : un flux NULL passe en nvarchar (SqlException 257,
// CONVERT ajoute) ; l'agent sans role refuse par ServiceIdentite.Juger (« Aucune habilitation », 403 sans corps) ; un « < » et un « & » bruts
// dans le XML du jeu rendaient le flux illisible (SecurityElement.Escape).
internal static class BancRejet
{
    private const string Greffe = "9317", Agent = "banc.rejet", NomAgent = "Rejet BANC";
    private const int IdV2Agent = 3170001;
    private const string Boite = "boite-infogreffe@exemple.invalid", Expediteur = "greffe-banc@exemple.invalid";

    /// <summary>Le flux XML d'une commande (le format de RIG_DEV, documentParIdentifiantCommande) : livraison, produit, objet.</summary>
    private static byte[] Flux(string reference, string produit, string siren, string? denomination, string requerant, string? email)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>{reference}</referenceCommande><dateHeureCommande>2026-09-30T08:34:26</dateHeureCommande></identifiantCommande>
              <referenceClient>1007121</referenceClient>
              <coordonneesLivraison>
                <adresseLigne1>{requerant}</adresseLigne1><adresseLigne3>60 AV DE LA VALLEE</adresseLigne3>
                <codePostal>13520</codePostal><bureauDistributeur>PARADOU</bureauDistributeur><codePays>FR</codePays>
                {(email is null ? "" : $"<adresseEmail>{email}</adresseEmail>")}
              </coordonneesLivraison>
              <document><identifiantSuiviCommande>526093000003092430</identifiantSuiviCommande>
                <identifiantDocument><typeDeProduit>{produit}</typeDeProduit>
                  <identifiantProduitSimple><codeGreffe>9317</codeGreffe><numeroGestion>2013B01745</numeroGestion><siren>{siren}</siren>
                  {(denomination is null ? "" : $"<nomDenoRequisition>{System.Security.SecurityElement.Escape(denomination)}</nomDenoRequisition>")}</identifiantProduitSimple>
                </identifiantDocument><nbExemplaires>1</nbExemplaires></document>
            </documentParIdentifiantCommande>
            """);

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "rejet en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwRejetCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwRejetGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));

        async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        Task Sql(string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(greffe.Connexion, sql, () => Executer(greffe.Connexion, sql, p));
        async Task<string> Valeur(string sql)
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }

        // L'agent (IdV2 = l'operateur de RIG v2), le greffe au catalogue.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'REJ', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_REJET', 'Banc CommandesWeb');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Rejet', 'BREJET', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_REJET' FROM soc.Compte WHERE CompteWindows = @a;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc des rejets"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que le rejet lit et ecrit, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de la copie de dev, 03/12/2026).
        await Sql("""
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL,
                DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL);
            CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_HEURE_FIN datetime NULL,
                LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NOT NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL,
                CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL, CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL,
                CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS) VALUES
                (3170101, 'DMD3170101', 'EDI reception 1', 'Q', 0, 'CMD_WEB'),
                (3170102, 'DMD3170102', 'EDI reception 2', 'Q', 1, 'CMD_WEB'),
                (3170106, 'DMD3170106', 'Autre', 'Q', 1, 'REQUI'),
                (3170108, 'DMD3170108', 'Validee', 'V', 1, 'CMD_WEB'),
                (3170109, 'DMD3170109', 'Inconnue', 'Z', 1, 'CMD_WEB'),
                (3170110, 'DMD3170110', 'EDI reception 10', 'Q', 0, 'CMD_WEB'),
                (3170111, 'DMD3170111', 'EDI reception 11', 'Q', 0, 'CMD_WEB');
            INSERT INTO v2.LIGNE_RAPP_GENE VALUES (3170201, 3170102, NULL, NULL), (3170202, 3170102, '20260901', 'W');
            """);
        async Task Commande(int id, int demande, string origine, string reference, int famille, string etat, byte[]? flux, string? siren = "349808923")
            => await Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ID_DMND, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, @d, @o, @r, @r, '20260930 08:34', @f, 'FA-CF', @s, 'ALPHA REJET SARL', CONVERT(varbinary(max), @flux), @e, '20260930')
                """, ("@id", id), ("@d", demande), ("@o", origine), ("@r", reference), ("@f", famille), ("@s", siren), ("@e", etat),
                ("@flux", (object?)flux ?? DBNull.Value));
        await Commande(3170401, 3170101, "IG", "IG-60930-REJ1", 5, "A",
                       Flux("IG-60930-REJ1", "FA-CF", "349808923", null, "DELTANOT ALPILLES", "requerant.banc@exemple.invalid"));
        await Commande(3170402, 3170102, "IG", "IG-60930-REJ2", 2, "T",
                       Flux("IG-60930-REJ2", "ET-CP", "412700002", "BETA <REJET> & FILS", "ETUDE BETA", null), siren: null);
        await Commande(3170403, 3170101, "IG", "IG-60930-REJ3", 5, "V", null);
        await Commande(3170404, 3170101, "IG", "IG-60930-REJ4", 5, "R", null);
        await Commande(3170405, 3170101, "MAN", "MAN-0001", 5, "A", null);
        await Commande(3170406, 3170106, "IG", "IG-60930-REJ6", 5, "A", null);
        await Commande(3170407, 3179999, "IG", "IG-60930-REJ7", 5, "A", null);
        await Commande(3170408, 3170108, "IG", "IG-60930-REJ8", 5, "A", null);
        await Commande(3170409, 3170109, "IG", "IG-60930-REJ9", 5, "A", null);
        await Commande(3170410, 3170110, "SL", "SL-60930-REJ10", 5, "A", null);
        await Commande(3170411, 3170111, "IG", "IG-60930-REJ11", 5, "A",
                       Flux("IG-60930-REJ11", "FA-CF", "349808923", null, "DELTANOT ALPILLES", "requerant.banc@exemple.invalid"));

        // Le vrai serveur en memoire : la boite de depot du banc (hors production : un .eml par courriel), la boite d'Infogreffe.
        var depot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "RigV3", "banc-rejet-cw", Guid.NewGuid().ToString("N"))).FullName;
        WebApplication Serveur(bool avecBoite) => ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
            s.Configuration["Courriels:Depot"] = depot;
            s.Configuration[RejetCommandesWeb.CleExpediteur] = Expediteur;
            if (avecBoite) s.Configuration[RejetCommandesWeb.CleDestinataire] = Boite;
        });
        await using var app = Serveur(avecBoite: true);
        await app.StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(HttpStatusCode Statut, ResultatGeste? R)> Rejeter(HttpClient client, int id, string? motif)
        {
            var geste = new GesteEcran(TypeGeste.Decider, [id.ToString(System.Globalization.CultureInfo.InvariantCulture)],
                motif is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [RoutesTraitementCommandesWeb.ChampMotif] = motif })
            { Nom = "Rejeter" };
            var reponse = await client.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.Rejeter, Greffe), geste, json);
            var corps = await reponse.Content.ReadAsStringAsync();
            // Une reponse sans ResultatGeste (401, 403, 404, 503) : son code et son corps, pour que l'ECHEC dise pourquoi.
            return (reponse.StatusCode, corps.Contains("\"fait\"", StringComparison.Ordinal)
                ? JsonSerializer.Deserialize<ResultatGeste>(corps, json) : new ResultatGeste(false, $"HTTP {(int)reponse.StatusCode} « {corps} »"));
        }
        Task<string> Ligne(int id) => Valeur($"""
            SELECT CONCAT(CMDWB_ETAT, '|', ISNULL(CMDWB_MOTIF, '(null)'), '|', ISNULL(CAST(CMDWB_ID_UTLST AS varchar(10)), '(null)'), '|',
                          ISNULL(CONVERT(varchar(10), CMDWB_DATE_TRAITEMENT, 120), '(null)'), '|', CONVERT(varchar(10), CMDWB_DATE_MODIFICATION, 120))
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = {id}
            """);
        Task<string> Demande(int id) => Valeur($"""
            SELECT CONCAT(DMND_ETAT_DEMANDE, '|', CAST(DMND_EN_COURS AS int), '|', ISNULL(DMND_NOM, '(null)'), '|', ISNULL(DMND_NOM_UTILISATEUR, '(null)'),
                          '|', ISNULL(CAST(DMND_ID_UTLST AS varchar(10)), '(null)'))
            FROM v2.DEMANDE WHERE DMND_ID_DMND = {id}
            """);
        Task<string> Journal() => Valeur("SELECT COUNT(*) FROM soc.Journal");
        string[] Eml() => Directory.GetFiles(depot, "*.eml");
        var jour = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var aTraiter = $"A|(null)|(null)|(null)|2026-09-30";

        // --- Les refus : rien d'ecrit, ni la commande, ni le journal, ni un courriel.
        var journal0 = await Journal();
        async Task Refus(string quoi, int id, string? motif, string message, string ligneAttendue)
        {
            var (s, r) = await Rejeter(http, id, motif);
            var lue = await Ligne(id);
            Exiger(s == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && r.Message == message && lue == ligneAttendue
                   && await Journal() == journal0 && Eml().Length == 0,
                $"{quoi} : refuse au mot pres de NéoRIG, rien d'ecrit (lu : {(int)s} « {r?.Message} », {lue})");
        }
        await Refus("sans motif", 3170401, null, RejetCommandesWeb.MotifRejetRequis, aTraiter);
        await Refus("motif d'espaces", 3170401, "   ", RejetCommandesWeb.MotifRejetRequis, aTraiter);
        Exiger(RejetCommandesWeb.MotifRejetRequis == "Indiquez le motif du rejet : il est communiqué au demandeur.",
            "le message du motif manquant est celui de TraitementCommandeWebErrors.MotifRejetRequis (TraitementCommandeWeb.cs:142-144)");
        await Refus("motif de 501 caracteres", 3170410, new string('m', 501), EcritureCommandesWeb.MotifTropLong, aTraiter);
        await Refus("commande introuvable", 3179998, "Doublon", EcritureCommandesWeb.Introuvable, "");
        await Refus("commande 3170403 deja validee", 3170403, "Doublon", EcritureCommandesWeb.DejaTraitee, "V|(null)|(null)|(null)|2026-09-30");
        await Refus("commande 3170404 deja rejetee", 3170404, "Doublon", EcritureCommandesWeb.DejaTraitee, "R|(null)|(null)|(null)|2026-09-30");
        await Refus("saisie au guichet", 3170405, "Doublon", RejetCommandesWeb.SaisieAuGuichet, aTraiter);
        await Refus("demande d'un autre processus (REQUI)", 3170406, "Doublon", RejetCommandesWeb.DemandeAutreProcessus, aTraiter);
        await Refus("demande absente", 3170407, "Doublon", RejetCommandesWeb.DemandeIntrouvable, aTraiter);
        await Refus("demande en cours deja validee", 3170408, "Doublon", "Le passage de l'état « V » à l'état « O » n'est pas autorisé.", aTraiter);
        await Refus("demande en cours d'etat inconnu", 3170409, "Doublon",
            "La demande est dans l'état « Z », que la V3 ne connaît pas. Aucune transition n'est possible depuis cet état.", aTraiter);
        Exiger(await Demande(3170106) == "Q|1|Autre|(null)|(null)" && await Demande(3170108) == "V|1|Validee|(null)|(null)",
            "les demandes des refus ne sont pas touchees");

        // --- A traiter, demande PAS en cours : rejetee, motif sans espaces de bord, date, operateur ; la demande laissee telle quelle.
        var (s1, r1) = await Rejeter(http, 3170401, "  SIREN inconnu au greffe  ");
        var eml1 = Eml();
        Exiger(s1 == HttpStatusCode.OK && r1 is { Fait: true } && r1.Message.StartsWith("Commande IG-60930-REJ1 rejetée. ", StringComparison.Ordinal)
               && await Ligne(3170401) == $"R|SIREN inconnu au greffe|{IdV2Agent}|{jour}|{jour}"
               && await Demande(3170101) == "Q|0|EDI reception 1|(null)|(null)",
            $"commande A rejetee : etat R, motif sans espaces de bord, date de traitement, operateur {IdV2Agent} ; demande pas en cours laissee telle "
            + $"quelle (lu : « {r1?.Message} », {await Ligne(3170401)}, demande {await Demande(3170101)})");
        Exiger(await Journal() == (int.Parse(journal0) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "le rejet est trace au journal des gestes (une ligne)");

        // --- Le courriel : hors production, UN .eml dans la boite de depot, que le message nomme ; rendu comme NéoRIG.
        Exiger(eml1.Length == 1 && r1?.Message.EndsWith(RejetCommandesWeb.Depose(Boite, eml1[0]), StringComparison.Ordinal) == true,
            $"le courriel a Infogreffe est range dans la boite de depot, et le message le dit (lu : {eml1.Length} fichier(s), « {r1?.Message} »)");
        if (eml1.Length == 1)
        {
            var (sujet, de, a, corps) = LireEml(eml1[0]);
            Exiger(sujet == $"Commande IG-60930-REJ1 rejetée par le greffe {Greffe}" && de.Contains(Expediteur, StringComparison.Ordinal)
                   && a.Contains(Boite, StringComparison.Ordinal),
                $"courriel : objet de MailRejetCommandeWeb.Render, expediteur et boite Infogreffe de la configuration (lu : « {sujet} », de {de}, a {a})");
            Exiger(corps.Contains(">SIREN inconnu au greffe</div>", StringComparison.Ordinal)
                   && corps.Contains("Le greffe 9317 a rejeté cette commande, pour le motif suivant :", StringComparison.Ordinal)
                   && corps.Contains(">requerant.banc@exemple.invalid</td>", StringComparison.Ordinal)
                   && corps.Contains(">DELTANOT ALPILLES</td>", StringComparison.Ordinal) && corps.Contains(">FA-CF</td>", StringComparison.Ordinal)
                   && corps.Contains(">349808923</td>", StringComparison.Ordinal) && corps.Contains(">30/09/2026</td>", StringComparison.Ordinal)
                   && !corps.Contains("{{", StringComparison.Ordinal) && !corps.Contains(Agent, StringComparison.Ordinal),
                "courriel : le motif, la commande (reference, date, produit, SIREN) et le requerant (nom, email) du flux ; aucun jeton laisse, "
                + "aucun login (le mail sort de RIG)");
        }
        Exiger(await Valeur("SELECT COUNT(*) FROM soc.CourrielEnvoye WHERE TypeModele = 'REJET_COMMANDE_WEB'") == "1"
               && await Valeur("SELECT COUNT(*) FROM soc.TraceEnvoi WHERE Etape = 'SMTP_IGNORE_DEV'") == "1",
            "courriel : enregistre (soc.CourrielEnvoye) et trace « envoi ignore hors production » (SMTP_IGNORE_DEV), comme tout courriel du socle");

        // --- En attente, demande EN COURS : rejetee ; la demande close « refusee » (O), son nom, son auteur, l'operateur ; la ligne de
        //     rapport ouverte soldee, l'autre non. Le mail echappe le HTML et dit l'email absent du flux.
        var (s2, r2) = await Rejeter(http, 3170402, "Commande en double");
        Exiger(s2 == HttpStatusCode.OK && r2 is { Fait: true } && await Ligne(3170402) == $"R|Commande en double|{IdV2Agent}|{jour}|{jour}",
            $"commande EN ATTENTE (T) rejetee (lu : « {r2?.Message} », {await Ligne(3170402)})");
        Exiger(await Demande(3170102) == $"O|0|Infogreffe - N° 60930-REJ2 du 30/09/2026|{NomAgent}|{IdV2Agent}",
            $"demande en cours : close refusee (O), nommee comme NomDemandeCommandeWeb, auteur et operateur (lu : {await Demande(3170102)})");
        Exiger(await Valeur("SELECT CONCAT(ISNULL(LRPGN_ETAT_DEMANDE_SORTIE, '-'), CASE WHEN LRPGN_HEURE_FIN IS NULL THEN '' ELSE '+' END) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_LRPGN = 3170201") == "O+"
               && await Valeur("SELECT CONCAT(LRPGN_ETAT_DEMANDE_SORTIE, CONVERT(varchar(10), LRPGN_HEURE_FIN, 120)) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_LRPGN = 3170202") == "W2026-09-01",
            "la ligne de rapport ouverte de la demande est soldee « O », la ligne deja close ne bouge pas");
        var eml2 = Eml().Except(eml1).ToArray();
        if (eml2.Length == 1)
        {
            var (_, _, _, corps) = LireEml(eml2[0]);
            Exiger(corps.Contains(">BETA &lt;REJET&gt; &amp; FILS</td>", StringComparison.Ordinal)
                   && corps.Contains(">absent de la commande reçue</td>", StringComparison.Ordinal) && corps.Contains(">412700002</td>", StringComparison.Ordinal),
                "courriel : la denomination du flux echappee (MailTemplate.Echapper), l'email absent DIT, le SIREN pris dans le flux");
        }
        else Exiger(false, $"courriel du second rejet : un .eml attendu, {eml2.Length} lu(s)");

        // --- Le jumeau du motif trop long : 500 caracteres passent.
        var (s500, r500) = await Rejeter(http, 3170410, new string('m', 500));
        Exiger(s500 == HttpStatusCode.OK && r500 is { Fait: true } && (await Ligne(3170410)).StartsWith("R|" + new string('m', 500) + "|", StringComparison.Ordinal),
            "jumeau : un motif de 500 caracteres est accepte (TransitionsCommandeWeb.LongueurMaxMotif)");

        // --- Sans boite Infogreffe configuree (NéoRIG : appsettings.json, vide) : le rejet reste ecrit, le message dit qu'Infogreffe
        //     n'est pas prevenu, aucun courriel.
        await using (var sansBoite = Serveur(avecBoite: false))
        {
            await sansBoite.StartAsync();
            var httpSans = sansBoite.GetTestClient();
            httpSans.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
            await Sql("UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT = 'A', CMDWB_MOTIF = NULL WHERE CMDWB_ID_CMDWB = 3170404");
            var avant = Eml().Length;
            var (s3, r3) = await Rejeter(httpSans, 3170404, "Hors ressort");
            Exiger(s3 == HttpStatusCode.OK && r3 is { Fait: true } && (await Ligne(3170404)).StartsWith("R|Hors ressort|", StringComparison.Ordinal)
                   && r3.Message == "Commande IG-60930-REJ4 rejetée. "
                      + RejetCommandesWeb.NonNotifie($"aucune boîte Infogreffe n'est configurée sur le serveur ({RejetCommandesWeb.CleDestinataire})")
                   && Eml().Length == avant,
                $"sans boite Infogreffe : le rejet reste ecrit, le message dit qu'Infogreffe n'est pas prevenu, aucun courriel (lu : « {r3?.Message} »)");
        }

        // --- Le PONT : « Decider Rejeter » d'une session lue en base part au serveur (le motif manquant y est refuse au mot pres de
        //     NéoRIG), puis la liste est relue.
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            // Les rejetees restent dans le tableau « À traiter », avec leur motif (lot 2 du plan « Commandes web : automate de traitement »).
            var rejeteesAvant = vue.Lignes.Count(l => l.SorteRaison == "rejet");
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3170411));
            var bande = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "OuvrirBande", V("Rejeter"));
            Exiger(bande.Panneau?.Pied?.Bande is { Rejet: true, ConfirmerRefuse: false, MotifSaisi: "" },
                "pont : en base, « Confirmer le rejet » est ouvert sans motif, comme NéoRIG (la confirmation suit « Rejeter… », "
                + "CommandesWebViewModel.cs:3042) ; la demonstration le garde ferme (section 5)");
            var sansMotif = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Decider", V("Rejeter"));
            Exiger(sansMotif.Message is { Severite: "avertissement", Texte: RejetCommandesWeb.MotifRejetRequis } && sansMotif.Panneau?.Id == 3170411
                   && await Ligne(3170411) == aTraiter,
                $"pont : « Confirmer le rejet » sans motif part au serveur, refuse au mot pres de NéoRIG ; la commande reste ouverte, rien d'ecrit (lu : « {sansMotif.Message?.Texte} »)");
            await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Texte", V(new { champ = "MotifSaisi", valeur = " Piece illisible " }));
            var apres = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Decider", V("Rejeter"));
            Exiger(apres.Message is { Severite: "succes" } m && m.Texte.StartsWith("Commande IG-60930-REJ11 rejetée. Le courriel à Infogreffe", StringComparison.Ordinal)
                   && await Ligne(3170411) == $"R|Piece illisible|{IdV2Agent}|{jour}|{jour}"
                   && apres.Lignes.Count(l => l.SorteRaison == "rejet") == rejeteesAvant + 1 && apres.Panneau?.Id != 3170411,
                $"pont : avec un motif, le rejet est ecrit par le serveur, la liste relue (rejetees d'« À traiter » {rejeteesAvant} -> "
                + $"{apres.Lignes.Count(l => l.SorteRaison == "rejet")}) et la suivante s'ouvre (lu : « {apres.Message?.Texte} »)");
            var vueRejetee = await EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, "Choisir", V(3170411));
            Exiger(apres.Lignes.SingleOrDefault(l => l.Id == 3170411) is { Raison: "Rejetée : Piece illisible" }
                   && vueRejetee.Panneau?.Traitee is { Rejetee: true, Motif: "Piece illisible" },
                "pont : la commande rejetee reste dans « À traiter », avec son motif relu de la base, en raison et dans son detail");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }

        // --- LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7) : le motif prepare revient ; TRAITEE ENTRE-TEMPS par un collegue ou par
        //     l'automate, la commande le dit, ce qui etait prepare n'est pas repris et rien ne part une seconde fois.
        JsonElement Reprise(SaisieDeSession? saisie) => JsonSerializer.SerializeToElement(saisie ?? new(new { }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var libre = (await EcranCommandesWeb.OuvrirAsync(client, Greffe)).Session;
        var idRepris = 3170499;
        await Commande(idRepris, 3170101, "IG", "IG-60930-REPRIS", 5, "A", null);
        await EcranCommandesWeb.AgirAsync(client, Greffe, libre, "Relire", V(null));
        await EcranCommandesWeb.AgirAsync(client, Greffe, libre, "Choisir", V(idRepris));
        await EcranCommandesWeb.AgirAsync(client, Greffe, libre, "OuvrirBande", V("Rejeter"));
        var preparee = await EcranCommandesWeb.AgirAsync(client, Greffe, libre, "Texte", V(new { champ = "MotifSaisi", valeur = "Doublon" }));
        EcranCommandesWeb.Fermer(libre);
        var revenue = await EcranCommandesWeb.RouvrirAsync(client, Greffe, Reprise(preparee.Saisie));
        Exiger(revenue.Panneau is { Id: var idRevenu, Pied.Bande: { Rejet: true, MotifSaisi: "Doublon" } } && idRevenu == idRepris
               && Reprise(revenue.Saisie).GetRawText() == Reprise(preparee.Saisie).GetRawText(),
            $"reprise : la commande et le motif de rejet prepare reviennent (lu : {revenue.Panneau?.Id}, « {revenue.Panneau?.Pied?.Bande?.MotifSaisi} »)");
        EcranCommandesWeb.Fermer(revenue.Session);
        await Sql($"UPDATE v2.COMMANDE_WEB SET CMDWB_ETAT = 'V', CMDWB_DATE_TRAITEMENT = GETDATE() WHERE CMDWB_ID_CMDWB = {idRepris}");
        var traitee = await EcranCommandesWeb.RouvrirAsync(client, Greffe, Reprise(preparee.Saisie));
        Exiger(traitee.Message is { Severite: "avertissement" } mt && mt.Texte.Contains("IG-60930-REPRIS", StringComparison.Ordinal)
               && mt.Texte.Contains("entre-temps", StringComparison.Ordinal) && traitee.Saisie is null && traitee.Panneau is { Pied: null, Traitee: not null },
            $"reprise : la commande validee entre-temps est dite, rien n'est repris (lu : « {traitee.Message?.Texte} »)");
        await EcranCommandesWeb.AgirAsync(client, Greffe, traitee.Session, "OuvrirBande", V("Rejeter"));
        await EcranCommandesWeb.AgirAsync(client, Greffe, traitee.Session, "Texte", V(new { champ = "MotifSaisi", valeur = "Doublon" }));
        var double_ = await EcranCommandesWeb.AgirAsync(client, Greffe, traitee.Session, "Decider", V("Rejeter"));
        Exiger(double_.Message?.Severite == "avertissement" && (await Ligne(idRepris)).StartsWith("V|", StringComparison.Ordinal),
            $"reprise : la commande deja traitee ne se decide pas une seconde fois (« {double_.Message?.Texte} », {await Ligne(idRepris)})");
        EcranCommandesWeb.Fermer(traitee.Session);
        var panne = await EcranCommandesWeb.RouvrirAsync(client, "0000", Reprise(preparee.Saisie));
        Exiger(panne.Panneau is null && Reprise(panne.Saisie).GetRawText() == Reprise(preparee.Saisie).GetRawText(),
            "reprise : la base ne repond pas, la saisie reste gardee telle quelle");
        EcranCommandesWeb.Fermer(panne.Session);

        try { Directory.Delete(depot, recursive: true); } catch (IOException) { }
    }

    /// <summary>Un .eml de la boite de depot (SmtpClient, SpecifiedPickupDirectory) : l'objet (mots encodes RFC 2047 decodes), l'expediteur,
    /// le destinataire et le corps (base64 ou quoted-printable decode).</summary>
    private static (string Sujet, string De, string A, string Corps) LireEml(string fichier)
    {
        var texte = File.ReadAllText(fichier, Encoding.ASCII).Replace("\r\n", "\n");
        var coupure = texte.IndexOf("\n\n", StringComparison.Ordinal);
        var entetes = Regex.Replace(texte[..coupure], @"\n[ \t]+", " ");
        var corps = texte[(coupure + 2)..];
        string Entete(string nom) => Regex.Match(entetes, $"^{nom}: (.*)$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Groups[1].Value.Trim();
        var sujet = Regex.Replace(Entete("Subject"), @"=\?utf-8\?([BQ])\?([^?]*)\?=\s*", m => m.Groups[1].Value.ToUpperInvariant() == "B"
            ? Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[2].Value))
            : DecoderQp(m.Groups[2].Value.Replace('_', ' ')), RegexOptions.IgnoreCase);
        var encodage = Entete("Content-Transfer-Encoding").ToLowerInvariant();
        var lisible = encodage == "base64" ? Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(corps, @"\s", "")))
                    : encodage == "quoted-printable" ? DecoderQp(corps) : corps;
        return (sujet, Entete("From"), Entete("To"), lisible);
    }

    private static string DecoderQp(string qp)
    {
        var sansCoupures = qp.Replace("=\n", "");
        var octets = new List<byte>();
        for (var i = 0; i < sansCoupures.Length; i++)
        {
            if (sansCoupures[i] == '=' && i + 2 < sansCoupures.Length && Uri.IsHexDigit(sansCoupures[i + 1]) && Uri.IsHexDigit(sansCoupures[i + 2]))
            {
                octets.Add(Convert.ToByte(sansCoupures.Substring(i + 1, 2), 16));
                i += 2;
            }
            else octets.Add((byte)sansCoupures[i]);
        }
        return Encoding.UTF8.GetString([.. octets]);
    }
}
