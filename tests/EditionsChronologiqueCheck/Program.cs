using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Greffes;
using UglyToad.PdfPig;

// ============================================================ LE BANC DU REGISTRE CHRONOLOGIQUE ET DES LETTRES A FACTURER (lot 16, 21/12/2026)
// SED-018 (certifier le registre chronologique sans laisser de trou entre deux editions) et SED-017 (garder les lettres de reclamation et de
// refus a facturer jusqu'a leur facture), R\carnet\socle-editions.json. Un controle par critere, qui cite son id ; la numerotation des criteres
// est celle du compte rendu du lot (le carnet n'est pas sur ce poste) : a recaler sur le carnet (docs/reconstruction/editions-chronologique.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si le registre ou la garde etaient faux :
//   - un registre de RIG v2 (2026/0056, clos le 14/12/2026 16:59:16) et ses formalites deja certifiees : le premier registre de la V3 doit
//     partir EXACTEMENT de sa fin et ne pas les reprendre ;
//   - le numero chrono F26/000013 donne sans formalite : un TROU -- le registre certifie est refuse (CONTRE-EPREUVE du lot : le controle des
//     numeros retire, le registre se certifie avec son trou) ; declare manquant (NUM-013), il est nomme au registre avec son motif ;
//   - une formalite d'un dossier AC (hors registre), une formalite saisie apres coup avec une date deja couverte (RIG v2 la laissait hors de
//     tout registre : la V3 la rattrape), le numero F26/000015 rendu en attente d'etre redonne ;
//   - deux editions successives : le second registre commence a la fin exacte du premier, plus aucune formalite non certifiee jusqu'a sa fin ;
//   - la suite signee alteree en base (borne, formalite, document) : le controle le voit ;
//   - des demandes abandonnees avec une lettre a facturer, facturee, au numero vide : la purge garde la premiere et la troisieme ;
//   - un agent sans la fonction REGR.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 980 000 et plus.
// fix-ok: banc NEUF ecrit en plusieurs passes (lot 16), pas un correctif -- la remise du PDF altere relisait la ligne deja alteree : les
// octets certifies sont gardes avant l'alteration ; puis l'arret du serveur avant sa liberation (bruit d'un service de fond a l'arret).
var echecs = new List<string>();
var reussis = 0;
void Exiger(bool ok, string quoi)
{
    if (ok) { reussis++; Console.WriteLine("  ok     " + quoi); }
    else { echecs.Add(quoi); Console.WriteLine("  ECHEC  " + quoi); }
}

try { await Banc.JouerAsync(Exiger); }
catch (Exception e)
{
    echecs.Add("exception : " + e);
    Console.WriteLine(e);
}
Console.WriteLine();
Console.WriteLine($"EditionsChronologiqueCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9392", Agent = "banc.chrono", Lecteur = "banc.chrono.lecteur", Amitel = "banc.chrono.amitel";
    private const int DossierB = 3980101, DossierAc = 3980102, Entreprise = 3980201, EntrepriseAc = 3980202, RegistreV2 = 3195;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Le dossier ou le banc range les PDF produits (relus par le banc, et a ouvrir a la main).</summary>
    private static readonly string Sortie = Path.Combine(Path.GetTempPath(), "EditionsChronologiqueCheck");

    private sealed record Bases(BaseJetable Commune, BaseJetable Greffe) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Greffe.DisposeAsync();
            await Commune.DisposeAsync();
        }
    }

    private static async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string> Valeur(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    private static string RacineDepot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    private static string Serre(string s) => Regex.Replace(s, @"\s+", "");

    private static string TexteDuPdf(byte[] pdf)
    {
        using var lu = PdfDocument.Open(pdf);
        return string.Join("\n", lu.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    private static byte[] Dezipper(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        using var flux = zip.Entries.First(e => e.Name.Length > 0).Open();
        using var copie = new MemoryStream();
        flux.CopyTo(copie);
        return copie.ToArray();
    }

    /// <summary>Le PDF d'une edition (son document dans GED_RIG), rangé aussi dans <see cref="Sortie"/> sous <paramref name="nom"/>.</summary>
    private static async Task<byte[]?> PdfDe(Bases b, int edition, string nom)
    {
        await using var cn = new SqlConnection(b.Greffe.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) CONVERT(varbinary(max), g.GDRG_FICHIER) FROM v2.DEMANDE_EDITION AS e
            JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION WHERE e.DMNED_ID_DMNED = @e ORDER BY g.GDRG_ID_GED_RIG DESC
            """, cn);
        cmd.Parameters.AddWithValue("@e", edition);
        if (await cmd.ExecuteScalarAsync() is not byte[] archive) return null;
        var pdf = Dezipper(archive);
        Directory.CreateDirectory(Sortie);
        await File.WriteAllBytesAsync(Path.Combine(Sortie, nom), pdf);
        return pdf;
    }

    /// <summary>Les deux bases, le greffe au catalogue, ses agents, les tables V2 aux types de RIG v2, les compteurs RC1 et RGCH.</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdChronoCommune");
        var greffe = await BaseJetable.CreerAsync("EdChronoGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'RCS', N'Registre');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_CHRONO', 'Banc du registre'), ('BANC_CHRONO_LECTURE', 'Banc : sans fonction'),
                ('BANC_CHRONO_AMITEL', 'Banc : purge');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel)
            SELECT v.IdV2, v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0, v.Amitel
            FROM (VALUES (3980901, @a, 'Chrono', 'BCHR', 0), (3980902, @l, 'Lecteur', 'BCLE', 0), (3980903, @m, 'Amitel', 'BCAM', 1))
                 v (IdV2, Compte, Prenom, Abrege, Amitel) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role)
            SELECT Id, CASE CompteWindows WHEN @a THEN 'BANC_CHRONO' WHEN @l THEN 'BANC_CHRONO_LECTURE' ELSE 'BANC_CHRONO_AMITEL' END FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
            SELECT v.Code, v.Libelle, 'PROCVB6' FROM (VALUES ('REGR', 'Edition - Registres du RCS'), ('ACC_DEMANDE_DELETE', 'Suppression d''une demande')) v (Code, Libelle)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_CHRONO', 'REGR'), ('BANC_CHRONO_AMITEL', 'ACC_DEMANDE_DELETE');
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur), ("@m", Amitel));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc du registre"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await Executer(greffe.Connexion, $"""
            -- Le moteur commun (colonnes et nullites de RIG_DEV, comme les bancs des lots 6 et 15).
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3980001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(40) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(160) NULL, GDRG_REFERENCE varchar(200) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(35) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_VIDIGED_X int NOT NULL DEFAULT (0),
                GDRG_GUID_VIDIGED uniqueidentifier NULL, GDRG_BASE_VIDIGED varchar(50) NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_NB_PAGE int NULL);
            CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(100) NULL, MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL,
                MQTT_EXTENSION varchar(10) NULL, MQTT_TYPE_MAQUETTE varchar(10) NULL, MQTT_CODE_PROCESSUS_COMPATIBLE varchar(40) NULL,
                MQTT_USE_DOCX bit NOT NULL, MQTT_ENTETE_FORMAT_PLIEUSE bit NOT NULL, MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL,
                MQTT_AFFICHER_VDOSSIER bit NOT NULL, MQTT_INFO_ERREUR_CONVERSION varchar(500) NULL);
            CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
                PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
                PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
                PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
                PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
            CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL,
                R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
            CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
                R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3980701, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(40) NULL, DMNED_NUM_ORDRE_GROUPE int NULL,
                DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_ID_INFDS int NULL, DMNED_DATE_CREATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_ENVOI_AU_COFFRE bit NULL, DMNED_ENVOI_PAR_MAIL bit NULL, DMNED_LIBELLE_SOURCE varchar(100) NULL,
                DMNED_ID_DMNED_REEDITEE int NULL, DMNED_INTERLOCUTEUR varchar(50) NULL, DMNED_ETAT_EMISSION varchar(5) NULL, DMNED_MEDIA varchar(10) NULL);
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du banc|Palais du banc', 'GREFFE DU BANC', 'GREFFE DU BANC', 'Palais du banc - 38000 GRENOBLE',
                '04.00.00.00.00', '04.00.00.00.01', 'Palais du banc');
            INSERT INTO v2.CODE_GREFFE VALUES ('{Greffe}', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');

            -- Le registre : les inscriptions (colonnes de RIG_DEV que le registre lit), leurs types, le registre authentique de RIG v2.
            CREATE TABLE v2.INSCRIPTION_RCS (INSRC_ID_INSRC int NOT NULL PRIMARY KEY, INSRC_NUM_CHRONO varchar(20) NULL, INSRC_TYPE_INS_RCS varchar(4) NULL,
                INSRC_DATE_FORMALITE datetime NULL, INSRC_DATE_EFFET_PPAL datetime NULL, INSRC_ID_RGAUT int NULL);
            CREATE TABLE v2.TYPE_INS_RCS (R_TYPEINSRCS_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_TYPEINSRCS_SIMPLIFIE_EDIT varchar(100) NULL);
            CREATE TABLE v2.REGISTRE_AUTHENTIQUE (RGAUT_ID_RGAUT int NOT NULL PRIMARY KEY, RGAUT_ID_LGEDT int NULL, RGAUT_TYPE_REGISTRE varchar(7) NOT NULL,
                RGAUT_DATE_CERTIFICAT datetime NULL, RGAUT_MIN varchar(50) NULL, RGAUT_MAX varchar(50) NULL, RGAUT_ID_UTLST int NULL,
                RGAUT_ETAT_REGISTRE varchar(2) NOT NULL, RGAUT_NUM_REGISTRE varchar(9) NOT NULL, RGAUT_DATE_MIN datetime NULL, RGAUT_DATE_MAX datetime NULL);
            INSERT INTO v2.TYPE_INS_RCS VALUES ('I', 'immatriculation'), ('M', 'modification'), ('R', 'radiation');
            -- Le dernier registre de RIG v2 (copie des valeurs de la ligne 3195 de RIG_DEV, lue le 21/12/2026, a la date du banc).
            INSERT INTO v2.REGISTRE_AUTHENTIQUE VALUES ({RegistreV2}, NULL, 'F', NULL, 'F26/000001', 'F26/000010', NULL, '1', '2026/0056',
                '20261211 16:39:36.000', '20261214 16:59:16.000');

            -- Les demandes que la purge lit (types de RIG_DEV, comme le banc du lot 17) et les lettres a facturer (toutes leurs colonnes).
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3980501, 1) NOT NULL PRIMARY KEY, DMND_ID_AFFRE int NULL, DMND_ID_DMND_INHIBITRICE int NULL,
                DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL DEFAULT (0),
                DMND_CODE_PROSS varchar(40) NULL, DMND_INHIBEE bit NOT NULL DEFAULT (0), DMND_TEXTE_INHIBITEUR varchar(255) NULL,
                DMND_DATE_CREATION datetime NULL DEFAULT (getdate()), DMND_DATE_MODIFICATION datetime NULL);
            CREATE TABLE v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA int IDENTITY(3980601, 1) NOT NULL PRIMARY KEY, RRAFA_DATE_CREATION datetime NOT NULL,
                RRAFA_ID_DSRCS int NULL, RRAFA_ID_DMND int NOT NULL, RRAFA_ID_EXRCC int NULL, RRAFA_CODE_PROSS varchar(40) NULL, RRAFA_CODE_ETAT varchar(1) NULL,
                RRAFA_NUMERO_FACTURE varchar(25) NULL, RRAFA_ID_NINSC int NULL, RRAFA_MODE_ENVOI varchar(4) NOT NULL);

            SET IDENTITY_INSERT rec.Entreprise ON;
            INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, FormeJuridique, EtatInfo, FicheSommaire) VALUES
                ({Entreprise}, '419800001', '', 'BANC CHRONO SARL', 'RL', 'C', 0), ({EntrepriseAc}, '419800002', '', 'AGENT COMMERCIAL DU BANC', 'RL', 'C', 0);
            SET IDENTITY_INSERT rec.Entreprise OFF;
            SET IDENTITY_INSERT rec.DossierRcs ON;
            INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans,
                CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl,
                AutoEntrepreneurRegularise) VALUES
                ({DossierB}, {Entreprise}, 'B1', '2026B09801', '419800001', '20260115', 'C', 0, 0, '20260115', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
                ({DossierAc}, {EntrepriseAc}, 'AC', '2026A09802', '419800002', '20260115', 'C', 0, 0, '20260115', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rec.DossierRcs OFF;

            -- Les compteurs : RC1 (chrono du registre, LASC 2 « F » « / » 6) et RGCH (numero du registre, ASC 4 « / » 4), formats de RIG_DEV.
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut, Chrono) VALUES
                ('RC1', 2026, 0, 'Chrono RCS', 'LASC', 2, 'F', '/', 6, 1, 20),
                ('RGCH', 2026, 0, 'Registre chrono', 'ASC', 4, '', '/', 4, 1, 56);
            """);
        return new Bases(commune, greffe);
    }

    /// <summary>Une inscription au registre de RIG v2 (son action, son dossier) ; <paramref name="rgaut"/> : deja certifiee par RIG v2.</summary>
    private static Task InscriptionAsync(Bases b, int id, string? chrono, string type, string date, int dossier = DossierB, int? rgaut = null)
        => Executer(b.Greffe.Connexion, """
            INSERT INTO v2.INSCRIPTION_RCS (INSRC_ID_INSRC, INSRC_NUM_CHRONO, INSRC_TYPE_INS_RCS, INSRC_DATE_FORMALITE, INSRC_ID_RGAUT)
            VALUES (@id, @c, @t, CONVERT(datetime, @d, 121), @r);
            INSERT INTO rec.ActionRegistre (IdDossier, IdInscriptionRegistre, CodeProcessus, EtatInfo, EtatAction, SurNotification)
            VALUES (@dossier, @id, 'B1_C', '1', '2', 0);
            """, ("@id", id), ("@c", chrono), ("@t", type), ("@d", date), ("@r", rgaut), ("@dossier", dossier));

    private static async Task<WebApplication> ServeurAsync(Bases b, Horloge horloge)
    {
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = b.Commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
            s.Configuration["Chaines:SignatureDeFondSecondes"] = "0";
            s.Services.AddSingleton<ICoffreCles>(new CoffreMemoire());
            s.Services.AddSingleton<TimeProvider>(horloge);
        });
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app, string compte)
    {
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return http;
    }

    private sealed record Reponse(HttpStatusCode Code, JsonElement Corps, string Brut)
    {
        public bool Fait => Corps.ValueKind == JsonValueKind.Object && Corps.TryGetProperty("fait", out var f) && f.GetBoolean();
        public string Message => Corps.ValueKind == JsonValueKind.Object && Corps.TryGetProperty("message", out var m) ? m.GetString() ?? ""
                                 : Corps.ValueKind == JsonValueKind.Object && Corps.TryGetProperty("motif", out var mo) ? mo.GetString() ?? "" : Brut;
        public string[] Ids => Corps.TryGetProperty("ids", out var i) ? [.. i.EnumerateArray().Select(x => x.GetString() ?? "")] : [];
    }

    private static async Task<Reponse> Editer(HttpClient http, string au, bool brouillon = false)
    {
        var r = await http.PostAsJsonAsync(RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Editions, Greffe),
                                           new EditionRegistreChronologique(DateOnly.Parse(au, CultureInfo.InvariantCulture), brouillon), Json);
        var brut = await r.Content.ReadAsStringAsync();
        JsonElement corps;
        try { corps = JsonDocument.Parse(brut).RootElement.Clone(); } catch (JsonException) { corps = default; }
        return new Reponse(r.StatusCode, corps, brut);
    }

    private static async Task<T?> Lire<T>(HttpClient http, string route)
    {
        var r = await http.GetAsync(route);
        return r.IsSuccessStatusCode ? await r.Content.ReadFromJsonAsync<T>(Json) : default;
    }

    private static Task<ControleRegistreChronologique?> Controler(HttpClient http)
        => Lire<ControleRegistreChronologique>(http, RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Controle, Greffe));

    private static string Defauts(ControleRegistreChronologique? c)
        => c is null ? "controle illisible" : c.Intact ? "intact" : string.Join(" | ", c.Defauts.Select(d => $"{d.Nature} {d.Registre} : {d.Detail}"));

    /// <summary>L'etat des ecritures du registre, pour prouver qu'un refus n'ecrit rien.</summary>
    private static Task<string> Empreinte(Bases b) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT((SELECT COUNT(*) FROM sed.RegistreChronologique), '|', (SELECT COUNT(*) FROM sed.FormaliteRegistre), '|',
                      (SELECT Chrono FROM num.Compteur WHERE Type = 'RGCH' AND Annee = 2026), '|', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '|',
                      (SELECT COUNT(*) FROM soc.Journal WHERE Famille IN ('registre-chronologique', 'demande')))
        """);

    internal static async Task JouerAsync(Action<bool, string> Exiger)
    {
        var racine = RacineDepot();
        await using var b = await PreparerAsync(racine);
        // Le jour du banc : vendredi 18/12/2026, 10:00 a Paris.
        var horloge = new Horloge { Instant = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero) };
        await using var app = await ServeurAsync(b, horloge);
        // Les chaines signees de la V3, ouvertes comme au passage du greffe (SOC-018) : la cle du greffe est en memoire du banc.
        await using (var cn = new SqlConnection(b.Greffe.Connexion))
        {
            await cn.OpenAsync();
            await app.Services.GetRequiredService<ServiceChaines>().OuvrirAsync(cn, Greffe, "Romance Standard Time", "banc", null);
        }
        var agent = Client(app, Agent);
        var lecteur = Client(app, Lecteur);

        // ============================================== LES FORMALITES
        // Certifiees par RIG v2 (registre 2026/0056) ; puis celles de la V3 a certifier ; F26/000013 donne sans formalite ; une formalite AC.
        for (var n = 1; n <= 10; n++)
            await InscriptionAsync(b, 3980000 + n, $"F26/{n:000000}", "M", $"2026-12-{10 + n / 5:00} 1{n % 10}:00:00.000", rgaut: RegistreV2);
        await InscriptionAsync(b, 3980011, "F26/000011", "I", "2026-12-15 09:00:00.000");
        await InscriptionAsync(b, 3980012, "F26/000012", "M", "2026-12-15 10:30:00.000");
        await InscriptionAsync(b, 3980014, "F26/000014", "R", "2026-12-16 11:00:00.000");
        await InscriptionAsync(b, 3980016, "F26/000016", "M", "2026-12-17 09:15:00.000");
        await InscriptionAsync(b, 3980017, "F26/000017", "M", "2026-12-17 15:00:00.000");
        await InscriptionAsync(b, 3980500, "F26/000500", "I", "2026-12-16 12:00:00.000", dossier: DossierAc);

        // ============================================== SED-018 : l'etat, d'ou part le premier registre de la V3
        var etat0 = await Lire<EtatRegistreChronologique>(agent, RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Etat, Greffe));
        Exiger(etat0 is { Dernier: null, SuiteDeRigV2: "2026/0056", EnAttente: 5 } && etat0.ProchainDu == new DateTime(2026, 12, 14, 16, 59, 16),
            $"SED-018 CA07 : le premier registre de la V3 prend la suite du dernier de RIG v2 (2026/0056, clos le 14/12/2026 16:59:16) ; les " +
            $"formalites certifiees par RIG v2 (INSRC_ID_RGAUT) et celle d'un dossier AC n'attendent pas : 5 en attente " +
            $"({etat0?.SuiteDeRigV2} {etat0?.ProchainDu:dd/MM/yyyy HH:mm:ss} {etat0?.EnAttente})");

        // ============================================== SED-018 CA03 : le TROU F26/000013 (contre-epreuve du lot)
        var avant = await Empreinte(b);
        var trou = await Editer(agent, "2026-12-16");
        Exiger(trou.Code == HttpStatusCode.UnprocessableEntity
               && trou.Message == "Le registre aurait un trou : le numéro F26/000013 n'est porté par aucune formalité et n'est pas déclaré manquant. " +
                                  "Déclarez-le manquant avec son motif (Numéros chrono manquants, NUM-013) ou attendez sa formalité : rien n'est certifié."
               && await Empreinte(b) == avant,
            $"SED-018 CA03 : un numero chrono donne sans formalite ni motif est un TROU entre deux numeros du registre : la certification est " +
            $"refusee au mot pres, rien n'est ecrit -- ni registre, ni formalite rattachee, ni edition, ni journal, ni numero RGCH consomme " +
            $"({(int)trou.Code} {trou.Message} ; {avant} -> {await Empreinte(b)})");

        // Le brouillon (registre « non certifie » de RIG v2) s'imprime, son trou nomme, sans rien certifier.
        var brouillon = await Editer(agent, "2026-12-16", brouillon: true);
        var pdfBrouillon = brouillon.Fait && brouillon.Ids.Length == 2 ? await PdfDe(b, int.Parse(brouillon.Ids[1], CultureInfo.InvariantCulture), "registre-brouillon.pdf") : null;
        var texteBrouillon = pdfBrouillon is null ? "" : Serre(TexteDuPdf(pdfBrouillon));
        var apresBrouillon = (await Empreinte(b)).Split('|');
        Exiger(brouillon.Fait && texteBrouillon.Contains(Serre("Registre des formalités non certifié (brouillon)")) && texteBrouillon.Contains(Serre("sans numéro (brouillon)"))
               && texteBrouillon.Contains(Serre("F26/000013 sans formalité ni motif (trou)")) && texteBrouillon.Contains("F26/000011") && texteBrouillon.Contains("F26/000014")
               && apresBrouillon[0] == "0" && apresBrouillon[1] == "0" && apresBrouillon[2] == "56",
            $"SED-018 CA05 : le brouillon (registre non certifie) est produit par le moteur commun, son trou F26/000013 nomme au document ; il ne " +
            $"prend aucun numero RGCH, ne rattache ni ne signe rien ({brouillon.Message} ; registres|formalites|RGCH = {string.Join("|", apresBrouillon.Take(3))})");

        // Declare manquant avec son motif (NUM-013, num.DeclarerManquant), le numero n'est plus un trou.
        await Executer(b.Greffe.Connexion, "EXEC num.DeclarerManquant @Type = 'RC1', @Numero = 'F26/000013', @Motif = N'formalité abandonnée après numérotation', @Compte = 'banc'");

        // ============================================== SED-018 CA01 : le premier registre certifie
        var r1 = await Editer(agent, "2026-12-16");
        var id1 = r1.Fait && r1.Ids.Length == 2 ? int.Parse(r1.Ids[1], CultureInfo.InvariantCulture) : 0;
        var pdf1 = id1 > 0 ? await PdfDe(b, id1, "registre-1-2026-0057.pdf") : null;
        var texte1 = pdf1 is null ? "" : TexteDuPdf(pdf1);
        var serre1 = Serre(texte1);
        var ligne1 = await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(Rang, '|', Numero, '|', CONVERT(varchar(23), Du, 121), '|', CONVERT(varchar(23), Au, 121), '|', Premier, '|', Dernier, '|',
                          Formalites, '|', Rattrapees, '|', Manquants, '|', SuiteDe, '|', LEFT(Signature, 3))
            FROM sed.RegistreChronologique WHERE Rang = 1
            """);
        Exiger(r1.Fait && r1.Ids.FirstOrDefault() == "2026/0057"
               && ligne1 == "1|2026/0057|2026-12-14 16:59:16.000|2026-12-16 11:00:00.000|F26/000011|F26/000014|3|0|1|2026/0056|E1:",
            $"SED-018 CA01 : le registre certifie prend le numero RGCH suivant (2026/0057), commence EXACTEMENT a la fin du registre 2026/0056 de " +
            $"RIG v2 et finit a sa derniere formalite du 16/12 ; F26/000011 a F26/000014 (3 formalites, F26/000013 manquant) ; signe ({r1.Message} ; {ligne1})");
        var rattachees1 = await Valeur(b.Greffe.Connexion,
            "SELECT STRING_AGG(Numero, ',') WITHIN GROUP (ORDER BY Numero) FROM sed.FormaliteRegistre WHERE IdRegistre = (SELECT Id FROM sed.RegistreChronologique WHERE Rang = 1)");
        Exiger(rattachees1 == "F26/000011,F26/000012,F26/000014",
            $"SED-018 CA01 : ses formalites sont rattachees (une seule fois) ; ni celles de RIG v2, ni le dossier AC (F26/000500), ni celles du 17/12 ({rattachees1})");
        Exiger(pdf1 is not null && serre1.Contains(Serre("Registre des formalités certifié par le Greffier")) && serre1.Contains(Serre("N° 2026/0057"))
               && serre1.Contains(Serre("Suite du registre n° 2026/0056, clos le 14/12/2026 16:59:16.000."))
               && serre1.Contains(Serre("du 14/12/2026 16:59:16.000 au 16/12/2026 11:00:00.000"))
               && serre1.Contains(Serre("du F26/000011 au F26/000014")) && serre1.Contains(Serre("F26/000013 manquant : formalité abandonnée après numérotation"))
               && serre1.Contains("BANCCHRONOSARL") && serre1.Contains("2026B09801") && !serre1.Contains("F26/000500") && !serre1.Contains("F26/000016")
               && Regex.Matches(texte1, @"F26/0000(11|12|14)").Count >= 3,
            $"SED-018 CA01 : le PDF du registre, relu : titre certifie, numero, suite du registre de RIG v2, periode exacte, numeros, formalites " +
            $"(denomination, numero de gestion), le numero manquant et son motif ; ni l'AC ni le 17/12 (PDF {Path.Combine(Sortie, "registre-1-2026-0057.pdf")})");
        var journal1 = await Valeur(b.Greffe.Connexion,
            "SELECT CONCAT(COUNT(*), '|', MAX(Verbe), '|', MAX(Ecran)) FROM soc.Journal WHERE Famille = 'registre-chronologique'");
        Exiger(journal1 == "1|a valide|Registres du RCS",
            $"SED-018 CA01 : la certification va au journal des gestes dans sa transaction (« a validé », ecran Registres du RCS) ({journal1})");

        // ============================================== SED-018 CA02 : la deuxieme edition, SANS TROU
        // Une formalite saisie apres coup, datee du 16/12 08:00 (deja couverte par le registre 2026/0057) : RIG v2 la laissait hors de tout
        // registre (sa selection part de MAX(RGAUT_DATE_MAX)) ; F26/000015 est rendu, en attente d'etre redonne (NUM-004).
        await InscriptionAsync(b, 3980018, "F26/000018", "M", "2026-12-16 08:00:00.000");
        await Executer(b.Greffe.Connexion, """
            INSERT INTO num.NumeroRendu (Serie, Annee, Jour, Chrono, Numero, Explication, Logiciel, Compte) VALUES ('RC1', 2026, 0, 15, 'F26/000015', 'rendu par le banc', 'V3', 'banc');
            """);
        var r2 = await Editer(agent, "2026-12-17");
        var id2 = r2.Fait && r2.Ids.Length == 2 ? int.Parse(r2.Ids[1], CultureInfo.InvariantCulture) : 0;
        var pdf2 = id2 > 0 ? await PdfDe(b, id2, "registre-2-2026-0058.pdf") : null;
        var serre2 = pdf2 is null ? "" : Serre(TexteDuPdf(pdf2));
        var suite = await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(r2.Numero, '|', CASE WHEN r2.Du = r1.Au THEN 'du=au' ELSE 'TROU' END, '|', CONVERT(varchar(23), r2.Au, 121), '|', r2.Formalites, '|',
                          r2.Rattrapees, '|', r2.Manquants, '|', r2.SuiteDe, '|', r2.Premier, '|', r2.Dernier)
            FROM sed.RegistreChronologique AS r1 JOIN sed.RegistreChronologique AS r2 ON r2.Rang = r1.Rang + 1 WHERE r1.Rang = 1
            """);
        Exiger(r2.Fait && suite == "2026/0058|du=au|2026-12-17 15:00:00.000|3|1|1|2026/0057|F26/000016|F26/000018",
            $"SED-018 CA02 : le registre suivant (2026/0058) commence a la fin EXACTE du precedent, au millieme ; il prend F26/000016, F26/000017 et " +
            $"RATTRAPE F26/000018 (datee du 16/12 08:00, deja couverte) ; F26/000015 rendu est explique ({r2.Message} ; {suite})");
        var etat2 = await Lire<EtatRegistreChronologique>(agent, RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Etat, Greffe));
        var nonCertifiees = await Valeur(b.Greffe.Connexion, """
            SELECT COUNT(*) FROM v2.INSCRIPTION_RCS AS i JOIN rec.ActionRegistre AS a ON a.IdInscriptionRegistre = i.INSRC_ID_INSRC
            JOIN rec.DossierRcs AS d ON d.Id = a.IdDossier AND d.TypeRcs NOT IN ('I1', 'I2', 'AC')
            WHERE i.INSRC_DATE_FORMALITE < '20261218' AND i.INSRC_ID_RGAUT IS NULL AND NOT EXISTS (SELECT 1 FROM sed.FormaliteRegistre f WHERE f.IdInscription = i.INSRC_ID_INSRC)
            """);
        Exiger(nonCertifiees == "0" && etat2 is { EnAttente: 0, Dernier.Numero: "2026/0058" } && etat2.ProchainDu == new DateTime(2026, 12, 17, 15, 0, 0),
            $"SED-018 CA02 : apres deux editions successives, AUCUNE formalite du registre jusqu'au 17/12 n'est hors registre (RIG v2 ou V3) ; le " +
            $"prochain partira du 17/12/2026 15:00:00 ({nonCertifiees} hors registre, {etat2?.EnAttente} en attente)");
        Exiger(pdf2 is not null && serre2.Contains(Serre("N° 2026/0058")) && serre2.Contains(Serre("Suite du registre n° 2026/0057, clos le 16/12/2026 11:00:00.000."))
               && serre2.Contains(Serre("du 16/12/2026 11:00:00.000 au 17/12/2026 15:00:00.000")) && serre2.Contains(Serre("F26/000018"))
               && serre2.Contains("rattrapée") && serre2.Contains(Serre("F26/000015 rendu, en attente d'être redonné"))
               && !serre2.Contains("F26/000011") && !serre2.Contains("F26/000014"),
            $"SED-018 CA02 : le second PDF, relu : il commence ou le premier finit (16/12/2026 11:00:00.000), nomme la formalite rattrapee et le numero " +
            $"rendu, ne reprend aucune formalite du premier (PDF {Path.Combine(Sortie, "registre-2-2026-0058.pdf")})");
        var encore = await Editer(agent, "2026-12-17");
        Exiger(encore.Code == HttpStatusCode.UnprocessableEntity
               && encore.Message == "Aucune formalité à inscrire au registre jusqu'au 17/12/2026 : toutes sont déjà certifiées. Aucun registre n'est produit."
               && (await Empreinte(b)).Split('|')[2] == "58",
            $"SED-018 CA02 : rejouer la meme edition ne certifie rien deux fois (aucune formalite ne l'est deux fois : cle de sed.FormaliteRegistre) " +
            $"et ne consomme aucun numero ({(int)encore.Code} {encore.Message})");
        var demain = await Editer(agent, "2026-12-19");
        Exiger(demain.Code == HttpStatusCode.UnprocessableEntity && demain.Message.StartsWith("Le registre s'édite jusqu'à aujourd'hui (18/12/2026) au plus", StringComparison.Ordinal),
            $"SED-018 CA02 : la fin ne depasse pas aujourd'hui, a l'heure du greffe ({demain.Message})");

        // ============================================== SED-018 CA04 : la suite signee et son controle
        var controle = await Controler(agent);
        Exiger(controle is { Intact: true, Registres: 2, Formalites: 6 },
            $"SED-018 CA04 : le controle refait chaque signature avec la cle PUBLIQUE en base (soc.CleSignature) et verifie la suite : 2 registres, " +
            $"6 formalites, intacte et sans trou ({Defauts(controle)})");
        string? garde = null;
        try { await Executer(b.Greffe.Connexion, "UPDATE sed.RegistreChronologique SET Formalites = Formalites WHERE Rang = 1"); }
        catch (SqlException e) { garde = e.Number + " " + e.Message; }
        Exiger(garde is not null && garde.StartsWith("51018", StringComparison.Ordinal),
            $"SED-018 CA04 : un registre certifie ne se modifie ni ne s'efface (la base le refuse) ({garde})");
        // Une alteration faite malgre la garde (declencheur coupe, comme un acces direct a la base) : le registre 2026/0057 finit une seconde plus tard.
        await Executer(b.Greffe.Connexion, """
            DISABLE TRIGGER sed.RegistreChronologique_Inalterable ON sed.RegistreChronologique;
            UPDATE sed.RegistreChronologique SET Au = DATEADD(second, 1, Au) WHERE Rang = 1;
            """);
        var altere = await Controler(agent);
        await Executer(b.Greffe.Connexion, """
            UPDATE sed.RegistreChronologique SET Au = DATEADD(second, -1, Au) WHERE Rang = 1;
            ENABLE TRIGGER sed.RegistreChronologique_Inalterable ON sed.RegistreChronologique;
            """);
        Exiger(altere is { Intact: false } && altere.Defauts.Any(d => d is { Nature: "ALTERE", Registre: "2026/0057" })
               && altere.Defauts.Any(d => d is { Nature: "TROU", Registre: "2026/0058" }) && (await Controler(agent))?.Intact == true,
            $"SED-018 CA04 : la borne d'un registre changee en base : sa signature ne correspond plus (ALTERE) et un TROU apparait entre les deux " +
            $"registres ; remise, la suite redevient intacte ({Defauts(altere)})");
        await Executer(b.Greffe.Connexion, "UPDATE v2.INSCRIPTION_RCS SET INSRC_NUM_CHRONO = 'F26/000099' WHERE INSRC_ID_INSRC = 3980016");
        var formaliteChangee = await Controler(agent);
        await Executer(b.Greffe.Connexion, "UPDATE v2.INSCRIPTION_RCS SET INSRC_NUM_CHRONO = 'F26/000016' WHERE INSRC_ID_INSRC = 3980016");
        var document = await Valeur(b.Greffe.Connexion, "SELECT Document FROM sed.RegistreChronologique WHERE Rang = 2");
        byte[] archiveCertifiee;
        await using (var cn = new SqlConnection(b.Greffe.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("SELECT CONVERT(varbinary(max), GDRG_FICHIER) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @d", cn);
            cmd.Parameters.AddWithValue("@d", document);
            archiveCertifiee = (byte[])(await cmd.ExecuteScalarAsync())!;
        }
        // Le PDF du registre 2026/0058 remplace dans la GED par un autre PDF (celui du brouillon).
        await Executer(b.Greffe.Connexion, """
            UPDATE g SET GDRG_FICHIER = (SELECT TOP (1) a.GDRG_FICHIER FROM v2.GED_RIG AS a JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_NUM_DOCUMENT_EDITION = a.GDRG_NUM_DOCUMENT
                                          WHERE e.DMNED_LIBELLE_DOCUMENT = 'Registre chronologique non certifié')
            FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = @d;
            """, ("@d", document));
        var documentChange = await Controler(agent);
        Exiger(formaliteChangee is { Intact: false } && formaliteChangee.Defauts.Any(d => d is { Nature: "FORMALITE", Registre: "2026/0058" })
               && documentChange is { Intact: false } && documentChange.Defauts.Any(d => d is { Nature: "DOCUMENT", Registre: "2026/0058" }),
            $"SED-018 CA04 : une formalite certifiee dont le numero change (FORMALITE) et le PDF du registre remplace dans la GED (DOCUMENT, " +
            $"empreinte SHA-256) sont vus ({Defauts(formaliteChangee)} || {Defauts(documentChange)})");
        await using (var cn = new SqlConnection(b.Greffe.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("UPDATE v2.GED_RIG SET GDRG_FICHIER = @f WHERE GDRG_NUM_DOCUMENT = @d", cn);
            cmd.Parameters.AddWithValue("@d", document);
            cmd.Parameters.Add(new SqlParameter("@f", System.Data.SqlDbType.Image) { Value = archiveCertifiee });
            await cmd.ExecuteNonQueryAsync();
        }
        // Le PDF remis : celui qui a ete certifie (meme empreinte), la suite redevient intacte.
        var pdfRemis = await PdfDe(b, id2, "registre-2-remis.pdf");
        Exiger((await Controler(agent))?.Intact == true && pdfRemis is not null && pdf2 is not null && SHA256.HashData(pdfRemis).SequenceEqual(SHA256.HashData(pdf2)),
            "SED-018 CA04 : formalite et document remis, le controle redevient intact");

        // ============================================== SED-018 CA06 : les droits
        var sansDroit = await Editer(lecteur, "2026-12-17");
        var controleSans = await lecteur.GetAsync(RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Controle, Greffe));
        var etatLecteur = await lecteur.GetAsync(RoutesRegistreChronologique.Pour(RoutesRegistreChronologique.Etat, Greffe));
        Exiger(sansDroit.Code == HttpStatusCode.Forbidden && sansDroit.Message == "Vous n'êtes pas autorisé à exécuter le processus 'REGR'."
               && controleSans.StatusCode == HttpStatusCode.Forbidden && etatLecteur.StatusCode == HttpStatusCode.OK,
            $"SED-018 CA06 : sans la fonction REGR de RIG v2, editer et controler le registre rendent 403 ; lire son etat reste ouvert a l'agent " +
            $"admis ({(int)sansDroit.Code}, {(int)controleSans.StatusCode}, {(int)etatLecteur.StatusCode})");

        // ============================================== SED-015 CA05 : un greffe sans fuseau n'a pas d'heure, rien n'est certifie a celle du serveur
        // La route lit l'heure du greffe par l'outil commun (HorlogeGreffe.MaintenantAsync / SansHeure, lot 35) : son refus garde le champ « motif ».
        var avantSansFuseau = await Empreinte(b);
        await Executer(b.Commune.Connexion, "UPDATE soc.Greffe SET Fuseau = NULL, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @c", ("@c", Greffe));
        var sansFuseau = await Editer(agent, "2026-12-18");
        await Executer(b.Commune.Connexion, "UPDATE soc.Greffe SET Fuseau = 'Romance Standard Time', ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @c",
                       ("@c", Greffe));
        Exiger(sansFuseau.Code == HttpStatusCode.Conflict
               && sansFuseau.Corps.ValueKind == JsonValueKind.Object && sansFuseau.Corps.TryGetProperty("motif", out var motifSansFuseau)
               && motifSansFuseau.GetString() == $"Le greffe {Greffe} n'a pas de fuseau au catalogue : son heure locale ne se lit pas (le saisir, SOC-007 T04)."
               && await Empreinte(b) == avantSansFuseau,
            $"SED-015 CA05 : le greffe sans fuseau au catalogue, l'edition du registre est refusee (409, champ « motif ») sans rien certifier a " +
            $"l'heure du serveur ({(int)sansFuseau.Code} {sansFuseau.Brut})");

        // ============================================== SED-017 : les lettres a facturer, gardees jusqu'a leur facture
        await Executer(b.Greffe.Connexion, $"""
            INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS) VALUES
                ('D2635000001', 'DCA refusé, lettre à facturer', 'X', 'DCA'), ('D2635000002', 'DCA refusé, lettre facturée', 'X', 'DCA'),
                ('D2635000003', 'DAS réclamé, facture au numéro vide', 'X', 'DAS'), ('D2635000004', 'abandonnée sans rien', 'X', 'DCA'),
                ('D2635000005', 'DCA en cours', 'A', 'DCA');
            INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_CODE_PROSS, RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_MODE_ENVOI)
            SELECT v.Le, {DossierB}, d.DMND_ID_DMND, v.Pross, v.Etat, v.Facture, v.Mode
            FROM (VALUES ('D2635000001', '20261201 10:00', 'DCA', 'O', NULL, 'LS'), ('D2635000002', '20261202 10:00', 'DCA', 'O', 'V3-26-000021', 'LRAR'),
                         ('D2635000003', '20261203 10:00', 'DAS', 'N', '', 'D'), ('D2635000005', '20261204 10:00', 'DCA', 'N', NULL, 'LS'))
                 v (Num, Le, Pross, Etat, Facture, Mode)
            JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = v.Num;
            """);
        var lettres = await Lire<LettreAFacturer[]>(agent, RoutesLettresAFacturer.Pour(RoutesLettresAFacturer.Liste, Greffe));
        var toutes = await Lire<LettreAFacturer[]>(agent, RoutesLettresAFacturer.Pour(RoutesLettresAFacturer.Liste, Greffe) + "?toutes=true&dossier=2026B09801");
        var autreDossier = await Lire<LettreAFacturer[]>(agent, RoutesLettresAFacturer.Pour(RoutesLettresAFacturer.Liste, Greffe) + "?dossier=2026B00000");
        Exiger(lettres is { Length: 3 } && lettres.Select(l => $"{l.Demande}:{l.Nature}:{l.ModeEnvoi}:{l.Facture ?? "-"}").SequenceEqual(
                   ["D2635000001:refus:LS:-", "D2635000003:réclamation:D:-", "D2635000005:réclamation:LS:-"])
               && lettres.All(l => l.Dossier == "2026B09801") && toutes is { Length: 4 } && toutes[1].Facture == "V3-26-000021" && autreDossier is { Length: 0 },
            $"SED-017 CA03 : la liste des lettres encore a facturer du greffe, les plus anciennes d'abord (un numero de facture vide compte comme " +
            $"non facture, comme la facture les lit) ; « toutes » ajoute la facturee et son numero ; filtre par dossier " +
            $"({string.Join(", ", lettres?.Select(l => $"{l.Demande} {l.Nature} {l.ModeEnvoi}") ?? [])} ; toutes : {toutes?.Length})");

        var amitel = Client(app, Amitel);
        async Task<(HttpStatusCode Code, ResultatPurgeDemandes? R, string Brut)> Purger(bool simuler)
        {
            var r = await amitel.PostAsJsonAsync(RoutesExploitation.Purge.Replace("{greffe}", Greffe, StringComparison.Ordinal), new PurgeDemandesAbandonnees(simuler), Json);
            var brut = await r.Content.ReadAsStringAsync();
            ResultatPurgeDemandes? lu = null;
            try { lu = JsonSerializer.Deserialize<ResultatPurgeDemandes>(brut, Json); } catch (JsonException) { }
            return (r.StatusCode, lu, brut);
        }
        string Decisions(ResultatPurgeDemandes? r) => r is null ? "" : string.Join(", ", r.Lignes.OrderBy(l => l.Numero, StringComparer.Ordinal)
            .Select(l => $"{l.Numero}:{l.Decision}{(l.Motif is null ? "" : ":" + l.Motif)}"));
        const string Garde = "lettre de réclamation ou de refus à facturer";

        var (codeSimu, simu, brutSimu) = await Purger(simuler: true);
        var etatsSimu = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(DMND_ETAT_DEMANDE, '') WITHIN GROUP (ORDER BY DMND_NUM_DEMANDE) FROM v2.DEMANDE");
        Exiger(codeSimu == HttpStatusCode.OK && simu is { Simulee: true }
               && Decisions(simu) == $"D2635000001:gardee:{Garde}, D2635000002:purgee, D2635000003:gardee:{Garde}, D2635000004:purgee" && etatsSimu == "XXXXA",
            $"SED-017 CA01 : « Simuler » montre la garde -- les demandes abandonnees qui portent une lettre encore a facturer sont gardees, avec " +
            $"leur motif -- sans rien ecrire ({Decisions(simu)} ; etats {etatsSimu} ; {(int)codeSimu} {(simu is null ? brutSimu : "")})");
        var (codePurge, purge, brutPurge) = await Purger(simuler: false);
        var apresPurge = await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT((SELECT STRING_AGG(CONCAT(DMND_NUM_DEMANDE, '=', DMND_ETAT_DEMANDE), ',') WITHIN GROUP (ORDER BY DMND_NUM_DEMANDE) FROM v2.DEMANDE), '|',
                          (SELECT STRING_AGG(CONCAT(d.DMND_NUM_DEMANDE, ':', ISNULL(x.RRAFA_NUMERO_FACTURE, 'a facturer')), ',') WITHIN GROUP (ORDER BY d.DMND_NUM_DEMANDE)
                           FROM v2.RECLAMATION_REFUS_A_FACTURER AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.RRAFA_ID_DMND))
            """);
        Exiger(codePurge == HttpStatusCode.OK && purge is { Fait: true, Purgees: 2, Gardees: 2 }
               && apresPurge == "D2635000001=T,D2635000003=T,D2635000005=A|D2635000001:a facturer,D2635000003:,D2635000005:a facturer",
            $"SED-017 CA01 : la purge des demandes abandonnees (SED-016) GARDE (etat T) celles qui portent une lettre de reclamation ou de refus " +
            $"encore a facturer, et la lettre avec ; RIG v2 les effacait avec leur demande ({Decisions(purge)} ; {apresPurge} ; {(int)codePurge} {(purge is null ? brutPurge : "")})");
        var gardeJournal = await Valeur(b.Greffe.Connexion,
            "SELECT COUNT(*) FROM sed.PurgeDemande WHERE Decision = 'gardee' AND Motif = @m", ("@m", Garde));
        Exiger(gardeJournal == "2" && apresPurge.Contains("D2635000002", StringComparison.Ordinal) is false,
            $"SED-017 CA02 : une lettre FACTUREE ne retient pas sa demande : D2635000002 est purgee avec sa lettre (la facture V3-26-000021 en garde " +
            $"la trace) ; les gardes sont au compte rendu avec leur motif ({gardeJournal} gardee(s) « {Garde} »)");

        // La facture arrive (le depot suivant numerote la lettre : FacturationV2) ; la demande, de nouveau abandonnee, part a la purge suivante.
        await Executer(b.Greffe.Connexion, """
            UPDATE x SET RRAFA_NUMERO_FACTURE = 'V3-26-000030' FROM v2.RECLAMATION_REFUS_A_FACTURER AS x JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = x.RRAFA_ID_DMND
            WHERE d.DMND_NUM_DEMANDE = 'D2635000001';
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'X' WHERE DMND_NUM_DEMANDE = 'D2635000001';
            """);
        var avantFacture = await Lire<LettreAFacturer[]>(agent, RoutesLettresAFacturer.Pour(RoutesLettresAFacturer.Liste, Greffe));
        var (_, purge2, brut2) = await Purger(simuler: false);
        var apresFacture = await Valeur(b.Greffe.Connexion,
            "SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2635000001'), '|', (SELECT COUNT(*) FROM v2.RECLAMATION_REFUS_A_FACTURER WHERE RRAFA_NUMERO_FACTURE = 'V3-26-000030'))");
        Exiger(avantFacture is { Length: 2 } && avantFacture.All(l => l.Demande != "D2635000001") && Decisions(purge2) == "D2635000001:purgee" && apresFacture == "0|0",
            $"SED-017 CA02 : jusqu'a leur facture seulement -- facturee (V3-26-000030), la lettre sort de la liste des lettres a facturer et sa " +
            $"demande abandonnee part a la purge suivante, avec elle ({Decisions(purge2)} ; {apresFacture} ; {(purge2 is null ? brut2 : "")})");

        // ============================================== SED-018 CA01 : un registre d'un jour ordinaire, sur plusieurs pages
        // (RIG_DEV : les registres 2026/0047 a 2026/0056 portent 100 a 300 formalites chacun, lu le 21/12/2026).
        await Executer(b.Greffe.Connexion, $"""
            DECLARE @n int = 19;
            WHILE @n <= 268
            BEGIN
                INSERT INTO v2.INSCRIPTION_RCS (INSRC_ID_INSRC, INSRC_NUM_CHRONO, INSRC_TYPE_INS_RCS, INSRC_DATE_FORMALITE)
                VALUES (3980000 + @n, CONCAT('F26/', RIGHT(CONCAT('000000', @n), 6)), 'M', DATEADD(second, @n * 10, '20261218 08:00:00'));
                INSERT INTO rec.ActionRegistre (IdDossier, IdInscriptionRegistre, CodeProcessus, EtatInfo, EtatAction, SurNotification)
                VALUES ({DossierB}, 3980000 + @n, 'B1_C', '1', '2', 0);
                SET @n += 1;
            END;
            UPDATE num.Compteur SET Chrono = 268 WHERE Type = 'RC1' AND Annee = 2026;
            """);
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var r3 = await Editer(agent, "2026-12-18");
        chrono.Stop();
        var id3 = r3.Fait && r3.Ids.Length == 2 ? int.Parse(r3.Ids[1], CultureInfo.InvariantCulture) : 0;
        var pdf3 = id3 > 0 ? await PdfDe(b, id3, "registre-3-2026-0059.pdf") : null;
        int pages3 = 0;
        var numeros3 = new HashSet<string>();
        var serre3 = "";
        if (pdf3 is not null)
        {
            using var lu = PdfDocument.Open(pdf3);
            pages3 = lu.NumberOfPages;
            var texte3 = TexteDuPdf(pdf3);
            serre3 = Serre(texte3);
            foreach (Match m in Regex.Matches(texte3, @"F26/0\d{5}")) numeros3.Add(m.Value);
        }
        var attendus3 = Enumerable.Range(19, 250).Select(n => $"F26/{n:000000}").ToHashSet();
        var controle3 = await Controler(agent);
        // Sans numero manquant, la liste le dit (« aucun ») et aucun tableau vide n'en reste (ni « Motif », titre de ses colonnes d'avant).
        Exiger(r3.Fait && r3.Ids.FirstOrDefault() == "2026/0059" && pages3 > 1 && attendus3.IsSubsetOf(numeros3) && controle3 is { Intact: true, Registres: 3, Formalites: 256 }
               && serre3.Contains(Serre("Numéros sans formalité : aucun.")) && !serre3.Contains("Motif"),
            $"SED-018 CA01 : un registre de 250 formalites (un jour ordinaire) est produit sur {pages3} pages en {chrono.ElapsedMilliseconds} ms, chaque numero " +
            $"F26/000019 a F26/000268 relu dans le PDF ({attendus3.Count(numeros3.Contains)}/250) ; la suite des 3 registres reste intacte ({r3.Message} ; {Defauts(controle3)})");
        await app.StopAsync();
    }
}

/// <summary>La cle de signature du banc : en memoire, une par greffe, jamais dans le magasin de cles de la personne qui lance le banc.</summary>
internal sealed class CoffreMemoire : ICoffreCles
{
    private readonly ConcurrentDictionary<string, ECDsa> cles = new();
    public ECDsa CleDuGreffe(string codeGreffe) => cles.GetOrAdd(codeGreffe, _ => ECDsa.Create(ECCurve.NamedCurves.nistP256));
    public string Conteneur(string codeGreffe) => $"memoire du banc EditionsChronologiqueCheck ({codeGreffe})";
}

/// <summary>Une horloge que le banc fixe : l'heure de la machine qui joue le banc n'entre dans aucun controle.</summary>
internal sealed class Horloge : TimeProvider
{
    public DateTimeOffset Instant { get; set; }
    public override DateTimeOffset GetUtcNow() => Instant;
}
