using RigV3.Bancs;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;
using static EditionsMoteurCheck.MaquetteBanc;

// ============================================================ LE BANC DU SUIVI DES DOCUMENTS PRODUITS (lot 12 du plan-78e3a1ea, 20/12/2026)
// SED-003 (suivre, reediter, supprimer ou restaurer un document deja produit) et SED-013 (afficher un document produit, un PDF ou une image, et
// en faire pivoter les pages), R\carnet\socle-editions.json. Un controle par critere, qui cite son id ; la numerotation des criteres est celle
// du compte rendu du lot (le carnet n'est pas sur ce poste) : a recaler sur le carnet (docs/reconstruction/editions-suivi.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si le suivi etait faux :
//   - un PDF de trois pages PRODUIT PAR LE MOTEUR COMMUN (lot 1) : une rotation ecrite sur la mauvaise page, ou pas ecrite, se lit dans le PDF ;
//   - une edition deposee au coffre-fort et une avec un courriel prepare : supprimees a tort (CONTRE-EPREUVE du lot : ce controle rendu rouge en
//     retirant le verdict de suppression du geste) ;
//   - une edition sans document, une en cours (PT), une image : reprises ou pivotees a tort ;
//   - l'agent sans POOL_EDIT : lirait ou ecrirait sans droit.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 940 000 et plus.

// fix-ok: le banc a ete ajuste trois fois sur des causes mesurees le 20/12/2026, pas pour faire taire un controle : l'extracteur de mots de PdfPig
// melange les lettres d'une page tournee (lettres du flux comparees) ; la reedition de l'avis au coffre-fort porte son libelle (deux lignes
// « coffre ») ; une edition NON produite passe par l'autre moteur (Facture.DocumentAsync, origin), hors de ce lot.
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
Console.WriteLine($"EditionsSuiviCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9382", Agent = "banc.suivi", Lecteur = "banc.lecteur";
    private const int Demande = 3940501, DemandeImage = 3940502, Dossier = 3940201;
    private const string NumeroDemande = "D2635300001", NumeroDemandeImage = "D2635300002", NumeroGestion = "2021B09001";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string> Valeur(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    private static byte[] Zip(string nom, byte[] contenu)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var e = z.CreateEntry(nom).Open()) e.Write(contenu);
        return m.ToArray();
    }

    private static string RacineDepot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    /// <summary>Les deux bases, le greffe au catalogue, ses agents (POOL_EDIT ou non) et les tables V2 du suivi, aux types de RIG v2.</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdSuiviCommune");
        var greffe = await BaseJetable.CreerAsync("EdSuiviGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EDI', N'Éditions');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_SUIVI', 'Banc du suivi'), ('BANC_LECTURE', 'Banc : sans POOL_EDIT');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Suivi', 'BSUI'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = @a THEN 'BANC_SUIVI' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'POOL_EDIT') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('POOL_EDIT', 'Pool d''édition lot 2', 'DLL');
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_SUIVI', 'POOL_EDIT');
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc du suivi"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await LiensDuJeu.PoserAsync(greffe.Connexion, () => Executer(greffe.Connexion, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3940001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL,
                GDRG_NB_PAGE int NULL);
            CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(100) NULL, MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL);
            CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
                PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
                PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
                PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
                PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
            CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL,
                R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
            CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
                R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3940401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(50) NULL,
                DMNED_NOMBRE_EXEMPLAIRE int NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_MODE_ENVOI int NULL, DMNED_ENVOI_AU_COFFRE bit NULL,
                DMNED_NOM_COFFRE_FORT varchar(255) NULL, DMNED_CODE_CFECP varchar(20) NULL, DMNED_ENVOI_PAR_MAIL bit NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(500) NULL, DMNED_EMAIL_TYPE varchar(50) NULL, DMNED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL,
                DMNED_TYPE_DOCUMENT varchar(10) NULL, DMNED_NUM_LRAR varchar(50) NULL, DMNED_ID_EMAIL_ENVOYE int NULL, DMNED_ID_DMNED_REEDITEE int NULL,
                DMNED_DATE_CREATION datetime NULL, DMNED_DATE_PRE_EMISSION datetime NULL, DMNED_DATE_PRE_GENERATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_INTERLOCUTEUR varchar(50) NULL, DMNED_ETAT_EMISSION varchar(5) NULL,
                DMNED_PLIEUSE_DATE_IMPRESSION datetime NULL, DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT datetime NULL, DMNED_PLIEUSE_DATE_REMISE datetime NULL);
            CREATE TABLE v2.DEMANDE_EDITION_SUPPRIMEE (DMNES_ID_DMNES int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMNES_ID_DMNED int NOT NULL,
                DMNES_ID_DMND int NULL, DMNES_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNES_ETAT_EMISSION varchar(5) NOT NULL,
                DMNES_LIBELLE_DOCUMENT varchar(255) NOT NULL, DMNES_CODE_MAQUETTE varchar(40) NULL, DMNES_TYPE_GENERATION varchar(32) NULL,
                DMNES_NUM_DOCUMENT_EDITION varchar(50) NULL, DMNES_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNES_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNES_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL, DMNES_IMPRESSION bit NULL, DMNES_AFF_AVANT_IMPRESSION bit NULL, DMNES_LOT varchar(255) NULL,
                DMNES_DATE_CREATION datetime NULL, DMNES_UTILISATEUR varchar(50) NULL, DMNES_ADRESSE_MAIL_DESTINATAIRE varchar(500) NULL,
                DMNES_AUTEUR_SUPPRESSION varchar(100) NULL, DMNES_DATE_SUPPRESSION datetime NULL);
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(50) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DETD_ID_DMNED int NOT NULL,
                DETD_SIREN varchar(9) NULL, DETD_IDENUM_ID varchar(50) NULL);
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, GEIDEDE_ID_DMNED int NOT NULL);
            CREATE TABLE v2.DEMAT_CFEC (CFEC_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CFEC_GUID_DOCUMENT uniqueidentifier NULL);
            CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY, LRARI_TYPE_DATE varchar(20) NULL, LRARI_DATE_RECEPTION datetime NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NOT NULL);
            CREATE TABLE v2.DEMANDE_EDITION_HISTO (DMNEH_ID_DMNEH int IDENTITY(1, 1) NOT NULL PRIMARY KEY,
                DMNEH_ID_DMNED int NOT NULL CONSTRAINT FK_BANC_SUIVI_HISTO FOREIGN KEY REFERENCES v2.DEMANDE_EDITION (DMNED_ID_DMNED));
            CREATE TABLE v2.JOURNAL_EVENEMENT (JREVT_ID_JREVT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, JREVT_NOM_TABLE varchar(255) NULL,
                JREVT_CHAMP_CLE varchar(255) NULL, JREVT_VALEUR_CLE varchar(255) NULL, JREVT_LIBELLE_EVENEMENT varchar(3000) NULL);
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du banc|Palais du banc', 'GREFFE DU BANC', 'GREFFE DU BANC', 'Palais du banc - 38000 GRENOBLE',
                '04.00.00.00.00', '04.00.00.00.01', 'Palais du banc');
            INSERT INTO v2.CODE_GREFFE VALUES ('9382', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            SET IDENTITY_INSERT rcs.Demande ON;
            INSERT INTO rcs.Demande (Id, NumeroDemande, Etat, CreeLe, CodeFonction) VALUES (3940501, 'D2635300001', 'V', '20261201', 'EDIT_BANC'), (3940502, 'D2635300002', 'V', '20261201', 'EDIT_BANC');
            SET IDENTITY_INSERT rcs.Demande OFF;
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdDossier) VALUES (3940501, 'Dossier', 'Principal', 3940201);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3940301, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
                (3940301, 3940301, '419400001', NULL, 'BANC SUIVI', 'RL');
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3940201, 3940301, 'B1', '2021B09001', '419400001', '20210115', 'C', 0, '20210115', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            """));
        return new Bases(commune, greffe);
    }

    private static async Task<WebApplication> ServeurAsync(Bases b)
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

    private static ClientServeur Pont(WebApplication app, string compte)
    {
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, compte);
        try { return new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
    }

    /// <summary>Un fichier range dans GED_RIG comme RIG v2 (une archive ZIP) ; rend son numero (un GUID, comme ceux du moteur).</summary>
    private static async Task<string> RangerAsync(Bases b, byte[] contenu, string extension)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, @x, @f, @nom, 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION', 'banc', SYSDATETIME())
            """, ("@n", numero), ("@x", extension), ("@f", Zip($"{numero}.{extension}", contenu)), ("@nom", $"{numero}.{extension}"));
        return numero;
    }

    /// <summary>Une edition ; rend son id.</summary>
    private static async Task<int> EditionAsync(Bases b, string libelle, string phase, DateTime creee, string? document = null, string? flux = null,
        int demande = Demande, string? maquette = "BANC_PAGES", string destinataire = "Maître Jean MANDATAIRE", string? courriel = null,
        string? utilisateur = null)
        => int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_MAQUETTE, DMNED_TYPE_GENERATION,
                DMNED_NUM_DOCUMENT_EDITION, DMNED_NUM_DOCUMENT_FLUX, DMNED_DESIGNATION_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_IMPRESSION,
                DMNED_AFF_AVANT_IMPRESSION, DMNED_CODE_PROCESSUS, DMNED_TYPE_PAPIER, DMNED_NOMBRE_EXEMPLAIRE, DMNED_ENVOI_AU_COFFRE, DMNED_ENVOI_PAR_MAIL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_DATE_CREATION, DMNED_UTILISATEUR)
            OUTPUT INSERTED.DMNED_ID_DMNED
            VALUES (@d, @p, @l, @m, 'FUSION_RIG', @doc, @f, @dest, '1 rue du Banc|38000 GRENOBLE', 1, 0, 'EDIT_BANC', 'NORMAL', 1, 0, 0, @mail, @c, @u)
            """, ("@d", demande), ("@p", phase), ("@l", libelle), ("@m", maquette), ("@doc", document), ("@f", flux), ("@dest", destinataire),
            ("@mail", courriel), ("@c", creee), ("@u", utilisateur)), CultureInfo.InvariantCulture);

    /// <summary>Une colonne d'une edition (vide : NULL ; « absente » : pas de ligne).</summary>
    private static Task<string> ColonneAsync(Bases b, int id, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT ISNULL(CONVERT(varchar(255), {colonne}), '') FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id "
                                     + "UNION ALL SELECT 'absente' WHERE NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id)", ("@id", id));

    /// <summary>Le PDF (ou l'image) du document <paramref name="numero"/> de la GED, decompresse.</summary>
    private static async Task<byte[]?> FichierGedAsync(Bases b, string numero)
    {
        await using var cn = new SqlConnection(b.Greffe.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT TOP (1) GDRG_FICHIER FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", cn);
        cmd.Parameters.AddWithValue("@n", numero);
        if (await cmd.ExecuteScalarAsync() is not byte[] archive) return null;
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        using var flux = zip.Entries.First(e => e.Name.Length > 0).Open();
        using var copie = new MemoryStream();
        await flux.CopyToAsync(copie);
        return copie.ToArray();
    }

    private static string Empreinte(byte[]? octets) => octets is null ? "" : Convert.ToHexString(SHA256.HashData(octets));

    /// <summary>Ce qu'un geste change : les editions, les supprimees, la GED et le journal des gestes.</summary>
    private static Task<string> EtatAsync(Bases b) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE_EDITION), ' / ', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_SUPPRIMEE), ' / ',
                      (SELECT COUNT(*) FROM v2.GED_RIG), ' / ', (SELECT STRING_AGG(CONVERT(varchar(64), HASHBYTES('SHA2_256', CONVERT(varbinary(max), GDRG_FICHIER)), 2), ',') WITHIN GROUP (ORDER BY GDRG_ID_GED_RIG) FROM v2.GED_RIG), ' / ',
                      (SELECT COUNT(*) FROM soc.Journal))
        """);

    private static Task<string> DernierJournalAsync(Bases b) => Valeur(b.Greffe.Connexion,
        "SELECT TOP (1) CONCAT(Verbe, '|', Ecran, '|', IdObjet, '|', Famille) FROM soc.Journal ORDER BY Id DESC");

    private static async Task<(HttpStatusCode Statut, ResultatGeste? R)> Poster<T>(HttpClient http, string route, T corps)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEditionsSuivi.Pour(route, Greffe), corps, Json);
        var texte = await reponse.Content.ReadAsStringAsync();
        ResultatGeste? r = null;
        try { r = JsonSerializer.Deserialize<ResultatGeste>(texte, Json); } catch (JsonException) { }
        return (reponse.StatusCode, r);
    }

    private static async Task<(HttpStatusCode Statut, DocumentsProduits? Lus)> Liste(HttpClient http, string requete = "")
    {
        var reponse = await http.GetAsync(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Liste, Greffe) + requete);
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<DocumentsProduits>(Json) : null);
    }

    private static string Ids(DocumentsProduits? lus) => lus is null ? "(rien)" : string.Join(",", lus.Documents.Select(d => (d.Supprimee ? "s" : "") + d.IdEdition));

    /// <summary>Le document produit par sa route ; une reponse en erreur rend un document vide dont le motif dit le statut et le corps.</summary>
    private static async Task<DocumentEdition?> Document(HttpClient http, int id)
    {
        var reponse = await http.GetAsync(RoutesEcransGeneres.DocumentEditionPour(Greffe, id));
        return reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<DocumentEdition>(Json)
            : new DocumentEdition("", null, null, $"{(int)reponse.StatusCode} : {await reponse.Content.ReadAsStringAsync()}");
    }

    /// <summary>Les rotations des pages d'un PDF (PdfPig) et le texte de chacune : ses lettres dans l'ordre du flux de la page, sans blancs --
    /// l'extracteur de mots de PdfPig melange les lettres d'une page tournee (« P P S a A U g G I e V E... »), pas l'ordre du flux.</summary>
    private static (int[] Rotations, string[] Textes) Pages(byte[]? pdf)
    {
        if (pdf is null) return ([], []);
        using var l = PdfDocument.Open(pdf);
        var pages = l.GetPages().ToArray();
        return ([.. pages.Select(p => p.Rotation.Value)],
                [.. pages.Select(p => string.Concat(p.Letters.Select(x => x.Value)).Replace(" ", "", StringComparison.Ordinal))]);
    }

    /// <summary>La maquette du banc : trois pages, chacune son mot, puis ce que le flux donne.</summary>
    private static string TroisPages()
    {
        var saut = P("<w:r><w:br w:type=\"page\"/></w:r>");
        return P(T("PAGE UN")) + P(T("AFFAIRE ") + Champ("TableStart:Affichage_PC") + Champ("TableStart:Infos_PC") + Champ("AffichagePC-InfosPC-NomAffaire")
                                + Champ("TableEnd:Infos_PC") + Champ("TableEnd:Affichage_PC"))
               + saut + P(T("PAGE DEUX")) + saut + P(T("PAGE TROIS"));
    }

    private const string Flux = """
        <?xml version="1.0" encoding="ISO-8859-1"?>
        <DOCUMENT LIBELLE="BANC"><ETAPE LIBELLE="Affichage PC"><OPERATION LIBELLE="Infos PC"><ULT LIBELLE="Nom Affaire" VALEUR="La SAS SUIVI BANC"/></OPERATION></ETAPE></DOCUMENT>
        """;

    // ================================================================ LE BANC

    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        await using var b = await PreparerAsync(RacineDepot());
        var docx = Docx(TroisPages(), P(T("SUIVI ENTETE")), P(T("SUIVI ENTETE")), P(T("Page ") + Page("PAGE") + T(" / ") + Page("NUMPAGES")));
        var numeroDocx = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, 'docx', @f, 'maquette.docx', 'MAQUETTE.MQTT_NUM_DOCUMENT_DOCX', 'banc', SYSDATETIME());
            INSERT INTO v2.MAQUETTE VALUES ('BANC_PAGES', 'Banc : trois pages', @n);
            """, ("@n", numeroDocx), ("@f", Zip("maquette.docx", docx)));
        var flux = await RangerAsync(b, Encoding.Latin1.GetBytes(Flux), "xml");

        var jour = DateTime.Today;
        await using var app = await ServeurAsync(b);
        using var http = Client(app, Agent);
        using var lecteur = Client(app, Lecteur);

        // Le document de trois pages, PRODUIT PAR LE MOTEUR COMMUN DU LOT 1 (route RoutesEditions.Produire).
        var e1 = await EditionAsync(b, "Certificat du banc", "C", jour.AddDays(-1).AddHours(9), flux: flux, utilisateur: Agent);
        var production = await http.PostAsJsonAsync(RoutesEditions.ProduirePour(Greffe), new DemandeProduction([e1]), Json);
        var docE1 = await ColonneAsync(b, e1, "DMNED_NUM_DOCUMENT_EDITION");
        var pdfE1 = await FichierGedAsync(b, docE1);
        exiger(production.StatusCode == HttpStatusCode.OK && Pages(pdfE1).Textes is [var p1, var p2, var p3]
               && p1.Contains("PAGEUN") && p1.Contains("SUIVIBANC") && p2.Contains("PAGEDEUX") && p3.Contains("PAGETROIS"),
            $"préalable : le moteur commun produit le document de trois pages ({(int)production.StatusCode}, {Pages(pdfE1).Textes.Length} page(s))");

        // Les autres documents produits : une copie du PDF chacun.
        var docCoffre = await RangerAsync(b, pdfE1!, "pdf");
        var e2 = await EditionAsync(b, "Avis déposé au coffre-fort", "E", jour.AddDays(-2), document: docCoffre);
        await Executer(b.Greffe.Connexion, "INSERT INTO v2.DEMAT_CFEC (CFEC_GUID_DOCUMENT) VALUES (@g)", ("@g", Guid.Parse(docCoffre)));
        var e3 = await EditionAsync(b, "Lettre avec courriel", "E", jour.AddDays(-3), document: await RangerAsync(b, pdfE1!, "pdf"),
                                    destinataire: "Société COURRIEL", courriel: "greffe.banc@exemple.fr");
        await Executer(b.Greffe.Connexion, "INSERT INTO v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMNED) VALUES (@id)", ("@id", e3));
        var e4 = await EditionAsync(b, "Lettre à régénérer", "E", jour.AddDays(-4), document: await RangerAsync(b, pdfE1!, "pdf"),
                                    flux: await RangerAsync(b, Encoding.Latin1.GetBytes(Flux), "xml"));
        var e5 = await EditionAsync(b, "Photo du pli", "E", jour.AddDays(-5), document: await RangerAsync(b, PngRouge(), "png"), demande: DemandeImage,
                                    maquette: null, destinataire: "Greffe");
        var e6 = await EditionAsync(b, "Lettre non produite", "C", jour.AddDays(-6));
        var e7 = await EditionAsync(b, "Lettre en cours d'impression", "PT", jour.AddDays(-7), document: await RangerAsync(b, pdfE1!, "pdf"));

        // ---------------------------------------------------------------- SED-003 CA08 : sans POOL_EDIT, rien a lire ni a ecrire.
        var etat0 = await EtatAsync(b);
        var (sansDroit, _) = await Liste(lecteur);
        var (refusDroit, _) = await Poster(lecteur, RoutesEditionsSuivi.Supprimer, new DocumentSuivi(e1));
        var (pivotDroit, _) = await Poster(lecteur, RoutesEditionsSuivi.Pivoter, new RotationPage(e1, 1, 90));
        exiger(sansDroit == HttpStatusCode.Forbidden && refusDroit == HttpStatusCode.Forbidden && pivotDroit == HttpStatusCode.Forbidden
               && await EtatAsync(b) == etat0,
            $"SED-003 CA08 : sans la fonction POOL_EDIT, la liste et les gestes rendent 403, rien n'est écrit ({(int)sansDroit}, {(int)refusDroit}, {(int)pivotDroit})");

        // ---------------------------------------------------------------- SED-003 CA01 : suivre les documents produits.
        var (statut, lus) = await Liste(http);
        var attendus = string.Join(",", new[] { e1, e2, e3, e4, e5, e7 });
        exiger(statut == HttpStatusCode.OK && SansSupprimees(lus) == attendus && lus!.Total == 6,
            $"SED-003 CA01 : la jumelle avec POOL_EDIT lit les documents produits, les plus récents d'abord, sans l'édition qui n'a pas de document ({Ids(lus)})");
        var l1 = lus?.Documents.FirstOrDefault(d => d.IdEdition == e1);
        exiger(l1 is { Reedition: "Originale", Pages: 3, Type: "application/pdf", Demande: NumeroDemande, Supprimee: false, MotifNonSupprimable: null }
               && l1.Etat.Length > 0 && lus!.Documents.First(d => d.IdEdition == e5).Type == "image/png",
            $"SED-003 CA01 : chaque document dit sa demande, son état, sa réédition, ses pages et son type ({l1?.Reedition}, {l1?.Etat}, {l1?.Pages}, {l1?.Type})");
        var (_, parLibelle) = await Liste(http, "?libelle=coffre");
        var (_, parDemande) = await Liste(http, "?numero=" + NumeroDemandeImage);
        var (_, parDossier) = await Liste(http, "?numero=" + NumeroGestion);
        var (_, parId) = await Liste(http, "?numero=" + e3);
        var (_, parCourriel) = await Liste(http, "?destinataire=greffe.banc");
        var (_, parJour) = await Liste(http, "?du=" + jour.AddDays(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var (_, miennes) = await Liste(http, "?mes=true");
        exiger(Ids(parLibelle) == $"{e2}" && Ids(parDemande) == $"{e5}" && Ids(parDossier) == string.Join(",", new[] { e1, e2, e3, e4, e7 })
               && Ids(parId) == $"{e3}" && Ids(parCourriel) == $"{e3}" && Ids(parJour) == $"{e2}" && Ids(miennes) == $"{e1}",
            $"SED-003 CA01 : les critères de la File des éditions -- libellé {Ids(parLibelle)}, demande {Ids(parDemande)}, dossier {Ids(parDossier)}, " +
            $"n° d'édition {Ids(parId)}, courriel {Ids(parCourriel)}, jour {Ids(parJour)}, mes éditions {Ids(miennes)}");

        // ---------------------------------------------------------------- SED-013 CA01 : afficher le document produit.
        // Une edition NON produite n'est pas un document produit : la route la passe a l'autre moteur (MaquettesV3, « Visualiser » d'origin,
        // decision du lot 22), hors de ce lot.
        var vuPdf = await Document(http, e1);
        var vuImage = await Document(http, e5);
        exiger(vuPdf is { Type: "application/pdf" } && Pages(vuPdf.Contenu).Textes.Length == 3 && vuImage is { Type: "image/png", Contenu.Length: > 0 },
            $"SED-013 CA01 : le document produit s'ouvre -- un PDF de trois pages, une image ({vuPdf?.Type ?? vuPdf?.Motif} ; {vuImage?.Type ?? vuImage?.Motif})");
        var client = Pont(app, Agent);
        var ouvertPdf = await EcranDocumentsProduits.DocumentAsync(client, Greffe, e1);
        var ouverteImage = await EcranDocumentsProduits.DocumentAsync(client, Greffe, e5);
        exiger(ouvertPdf is { Mode: EcranDocumentsProduits.Affiche, Pages: 3, Document.Type: "application/pdf" }
               && ouverteImage is { Mode: EcranDocumentsProduits.Affiche, Pages: 1, Document.Type: "image/png" },
            $"SED-013 CA01 : le pont de l'écran ouvre le PDF avec ses trois pages et l'image ({ouvertPdf.Mode} {ouvertPdf.Pages}, {ouverteImage.Mode})");

        // ---------------------------------------------------------------- SED-013 CA03 : ce qui ne pivote pas, sans rien ecrire.
        var etat1 = await EtatAsync(b);
        async Task<string> Motif(RotationPage r) => (await Poster(http, RoutesEditionsSuivi.Pivoter, r)) is (HttpStatusCode.UnprocessableEntity, { } x) ? x.Message : "(pas un refus)";
        var mAngle = await Motif(new RotationPage(e1, 1, 45));
        var mPage = await Motif(new RotationPage(e1, 9, 90));
        var mImage = await Motif(new RotationPage(e5, 1, 90));
        var mRien = await Motif(new RotationPage(e6, 1, 90));
        var mEnCours = await Motif(new RotationPage(e7, 1, 90));
        exiger(mAngle == "Une page pivote de 90°, de -90° ou de 180°, pas de 45°." && mPage == "Le document a 3 pages : la page 9 n'existe pas."
               && mImage.StartsWith("Une image pivote à l'écran seulement", StringComparison.Ordinal)
               && mRien == "Le document de l'édition « Lettre non produite » n'est pas produit : rien à pivoter."
               && mEnCours.StartsWith("L'édition « Lettre en cours d'impression » est en cours de traitement", StringComparison.Ordinal)
               && await EtatAsync(b) == etat1,
            $"SED-013 CA03 : un angle hors des trois, une page absente, une image, une édition sans document ou en cours ne pivotent pas, rien n'est écrit " +
            $"(« {mAngle} », « {mPage} », « {mImage} », « {mRien} », « {mEnCours} »)");

        // ---------------------------------------------------------------- SED-013 CA02 : pivoter une page, ecrite dans le PDF.
        var journalAvant = int.Parse(await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM soc.Journal"), CultureInfo.InvariantCulture);
        var (sPivot, rPivot) = await Poster(http, RoutesEditionsSuivi.Pivoter, new RotationPage(e1, 2, 90));
        var apres90 = Pages(await FichierGedAsync(b, docE1));
        exiger(sPivot == HttpStatusCode.OK && apres90.Rotations is [0, 90, 0] && apres90.Textes is [_, var t2, _] && t2.Contains("PAGEDEUX")
               && await ColonneAsync(b, e1, "DMNED_NUM_DOCUMENT_EDITION") == docE1,
            $"SED-013 CA02 : la page 2 pivote de 90°, écrite dans le PDF de la GED sous le même numéro, les pages 1 et 3 intactes ({string.Join("/", apres90.Rotations)}, " +
            $"« {string.Join(" | ", apres90.Textes)} », « {rPivot?.Message} »)");
        exiger(await DernierJournalAsync(b) == $"a modifie|Documents produits|{e1}|demande"
               && int.Parse(await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM soc.Journal"), CultureInfo.InvariantCulture) == journalAvant + 1,
            $"SED-013 CA02 : la rotation est au journal des gestes ({await DernierJournalAsync(b)})");
        await Poster(http, RoutesEditionsSuivi.Pivoter, new RotationPage(e1, 2, -90));
        var inverse = Pages((await Document(http, e1))?.Contenu);
        await Poster(http, RoutesEditionsSuivi.Pivoter, new RotationPage(e1, 3, 180));
        var parPont = await EcranDocumentsProduits.AgirAsync(client, Greffe, new GesteDocumentVue(EcranDocumentsProduits.Pivoter, e1, Page: 1, Angle: -90));
        var final = Pages((await Document(http, e1))?.Contenu);
        exiger(inverse.Rotations is [0, 0, 0] && parPont.Fait && final.Rotations is [270, 0, 180] && final.Textes.Length == 3,
            $"SED-013 CA02 : la rotation inverse rend la page d'avant ({string.Join("/", inverse.Rotations)}) ; 180° et -90° (par le pont) se lisent " +
            $"dans le document relu ({string.Join("/", final.Rotations)})");

        // ---------------------------------------------------------------- SED-003 CA03 : reediter (simple reemission).
        var etat2 = await EtatAsync(b);
        var mSans = (await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e6, ModesReedition.Simple, false))).R?.Message;
        var mCours = (await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e7, ModesReedition.Simple, false))).R?.Message;
        var mMode = (await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e1, "photocopie", false))).R?.Message;
        exiger(mSans == "Le document de l'édition « Lettre non produite » n'est pas produit : une simple réémission n'a rien à recopier."
               && (mCours ?? "").Contains("en cours de traitement", StringComparison.Ordinal) && (mMode ?? "").StartsWith("« photocopie » n'est pas une reprise", StringComparison.Ordinal)
               && await EtatAsync(b) == etat2,
            $"SED-003 CA03 : une édition sans document, en cours, ou une reprise inconnue ne se rééditent pas, rien n'est écrit (« {mSans} », « {mCours} », « {mMode} »)");
        // La reedition ne part jamais a la mise sous pli d'Amitel (OPE_TABLOT2.cs:762-766, tag 2026.6.6) ; son jumeau d'une file du greffe garde la sienne.
        var lots = new List<string>();
        var lotE1 = await ColonneAsync(b, e1, "DMNED_LOT");
        foreach (var lot in new[] { "AMIJUD", "JUD_BANC" })
        {
            await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION SET DMNED_LOT = @l WHERE DMNED_ID_DMNED = @i", ("@l", lot), ("@i", e1));
            var (_, rLot) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e1, ModesReedition.Simple, false));
            var nLot = int.Parse(rLot?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
            lots.Add(await ColonneAsync(b, nLot, "DMNED_LOT"));
            await Executer(b.Greffe.Connexion, "DELETE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @i", ("@i", nLot));
        }
        await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION SET DMNED_LOT = NULLIF(@l, '') WHERE DMNED_ID_DMNED = @i", ("@l", lotE1), ("@i", e1));
        exiger(lots is ["", "JUD_BANC"], $"SED-003 CA03 : la réédition d'une lettre de la file Amitel perd sa file, celle d'une file du greffe la garde (« {string.Join(" », « ", lots)} »)");
        var (sSimple, rSimple) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e1, ModesReedition.Simple, false));
        var n1 = int.Parse(rSimple?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        var docN1 = await ColonneAsync(b, n1, "DMNED_NUM_DOCUMENT_EDITION");
        exiger(sSimple == HttpStatusCode.OK && await ColonneAsync(b, n1, "DMNED_ID_DMNED_REEDITEE") == e1.ToString(CultureInfo.InvariantCulture)
               && docN1.Length > 0 && docN1 != docE1 && Empreinte(await FichierGedAsync(b, docN1)) == Empreinte(await FichierGedAsync(b, docE1))
               && await ColonneAsync(b, n1, "DMNED_PHASE_TRAITEMENT") == "G" && await ColonneAsync(b, n1, "DMNED_UTILISATEUR") == Agent
               && rSimple!.Editions is [{ Produite: true } en] && en.IdEdition == n1,
            $"SED-003 CA03 : la simple réémission crée la réédition {n1} de {e1}, son document recopié sous un numéro neuf, « générée », au nom de l'agent (« {rSimple?.Message} »)");
        var (_, apresReedition) = await Liste(http);
        exiger(apresReedition?.Documents.FirstOrDefault(d => d.IdEdition == e1)?.Reedition == "Originale Rééditée"
               && apresReedition.Documents.FirstOrDefault(d => d.IdEdition == n1) is { Reedition: "Réédition", IdReeditee: var ie } && ie == e1
               && (await DernierJournalAsync(b)).StartsWith($"a cree|Documents produits|{n1}|", StringComparison.Ordinal),
            $"SED-003 CA03 : la liste dit « Originale Rééditée » et « Réédition » ; la réédition est au journal ({await DernierJournalAsync(b)})");

        // ---------------------------------------------------------------- SED-003 CA04 : reediter en refaisant le document (moteur commun).
        var (sDoc, rDoc) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e4, ModesReedition.Document, false));
        var n2 = int.Parse(rDoc?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        var docN2 = await ColonneAsync(b, n2, "DMNED_NUM_DOCUMENT_EDITION");
        var refait = Pages(await FichierGedAsync(b, docN2));
        var fluxN2 = await ColonneAsync(b, n2, "DMNED_NUM_DOCUMENT_FLUX");
        exiger(sDoc == HttpStatusCode.OK && rDoc is { Avertissement: false, Editions: [{ Produite: true }] } && docN2.Length > 0
               && docN2 != await ColonneAsync(b, e4, "DMNED_NUM_DOCUMENT_EDITION") && refait.Textes is [var r1, _, _] && r1.Contains("SUIVIBANC")
               && fluxN2.Length > 0 && fluxN2 != await ColonneAsync(b, e4, "DMNED_NUM_DOCUMENT_FLUX") && await ColonneAsync(b, n2, "DMNED_PHASE_TRAITEMENT") == "P",
            $"SED-003 CA04 : la régénération du document refait le PDF par le moteur commun, depuis la copie du flux (« {rDoc?.Message} », {refait.Textes.Length} page(s))");
        var (sDon, rDon) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e4, ModesReedition.Donnees, false));
        var n3 = int.Parse(rDon?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        exiger(sDon == HttpStatusCode.OK && rDon is { Avertissement: true } && await ColonneAsync(b, n3, "DMNED_PHASE_TRAITEMENT") == "C"
               && await ColonneAsync(b, n3, "DMNED_NUM_DOCUMENT_FLUX") == "" && await ColonneAsync(b, n3, "DMNED_NUM_DOCUMENT_EDITION") == "",
            $"SED-003 CA04 : la régénération des données retire le flux ; sans données à relire, la réédition attend « à générer » avec le motif du moteur (« {rDon?.Message} »)");

        // ---------------------------------------------------------------- SED-003 CA05 : « Supprimer l'ancienne édition ».
        var (sGarde, rGarde) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(e2, ModesReedition.Simple, true));
        var n4 = int.Parse(rGarde?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        exiger(sGarde == HttpStatusCode.OK && rGarde is { Avertissement: true }
               && rGarde.Message.Contains("L'ancienne édition ne peut pas être supprimée. Elle est conservée et la nouvelle édition sera une réédition.", StringComparison.Ordinal)
               && await ColonneAsync(b, e2, "DMNED_PHASE_TRAITEMENT") == "E" && await ColonneAsync(b, n4, "DMNED_ID_DMNED_REEDITEE") == e2.ToString(CultureInfo.InvariantCulture),
            $"SED-003 CA05 : l'ancienne déposée au coffre-fort est conservée, la nouvelle est une réédition, le message de RIG v2 le dit (« {rGarde?.Message} »)");
        var (sRemplace, rRemplace) = await Poster(http, RoutesEditionsSuivi.Reediter, new ReeditionDocument(n1, ModesReedition.Simple, true));
        var n5 = int.Parse(rRemplace?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        exiger(sRemplace == HttpStatusCode.OK && rRemplace is { Avertissement: false } && await ColonneAsync(b, n1, "DMNED_ID_DMND") == "absente"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.DEMANDE_EDITION_SUPPRIMEE WHERE DMNES_ID_DMNED = @id", ("@id", n1)) == "1"
               && await ColonneAsync(b, n5, "DMNED_ID_DMNED_REEDITEE") == e1.ToString(CultureInfo.InvariantCulture),
            $"SED-003 CA05 : une ancienne supprimable est remplacée -- supprimée (copie dans les supprimées), la nouvelle {n5} n'est pas sa réédition (« {rRemplace?.Message} »)");

        // ---------------------------------------------------------------- SED-003 CA06 : supprimer (CONTRE-EPREUVE du lot sur le premier controle).
        var etat3 = await EtatAsync(b);
        var (sCoffre, rCoffre) = await Poster(http, RoutesEditionsSuivi.Supprimer, new DocumentSuivi(e2));
        var (sCourriel, rCourriel) = await Poster(http, RoutesEditionsSuivi.Supprimer, new DocumentSuivi(e3));
        var parLePont = await EcranDocumentsProduits.AgirAsync(client, Greffe, new GesteDocumentVue(EcranDocumentsProduits.Supprimer, e2));
        exiger(sCoffre == HttpStatusCode.UnprocessableEntity && rCoffre?.Message == "Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort."
               && sCourriel == HttpStatusCode.UnprocessableEntity
               && rCourriel?.Message == "RIG v2 ne retire pas l'édition « Lettre avec courriel » : un courriel y est préparé, et il en garde la trace."
               && !parLePont.Fait && parLePont.Message == rCoffre.Message && await EtatAsync(b) == etat3,
            $"SED-003 CA06 : une édition déposée au coffre-fort ou avec un courriel préparé ne se supprime pas, le motif de RIG v2 au mot près, rien n'est écrit " +
            $"(« {rCoffre?.Message} », « {rCourriel?.Message} »)");
        var (_, verdicts) = await Liste(http);
        exiger(verdicts?.Documents.First(d => d.IdEdition == e2).MotifNonSupprimable == rCoffre?.Message
               && verdicts?.Documents.First(d => d.IdEdition == e3).MotifNonSupprimable == rCourriel?.Message
               && verdicts?.Documents.First(d => d.IdEdition == e1).MotifNonSupprimable is null
               && (verdicts?.Documents.First(d => d.IdEdition == e7).MotifNonSupprimable ?? "").Contains("la traite en ce moment", StringComparison.Ordinal),
            "SED-003 CA06 : la liste donne le même verdict avant le geste (« Supprimer » grisé avec son motif)");
        var (sSuppr, rSuppr) = await Poster(http, RoutesEditionsSuivi.Supprimer, new DocumentSuivi(e1));
        exiger(sSuppr == HttpStatusCode.OK && await ColonneAsync(b, e1, "DMNED_ID_DMND") == "absente"
               && await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(DMNES_AUTEUR_SUPPRESSION), '') FROM v2.DEMANDE_EDITION_SUPPRIMEE WHERE DMNES_ID_DMNED = @id", ("@id", e1)) == Agent
               && await ColonneAsync(b, n5, "DMNED_ID_DMNED_REEDITEE") == ""
               && await DernierJournalAsync(b) == $"a supprime|Documents produits|{e1}|demande",
            $"SED-003 CA06 : la jumelle supprimable se supprime -- copiée dans v2.DEMANDE_EDITION_SUPPRIMEE à son auteur, sa réédition détachée, au journal (« {rSuppr?.Message} »)");

        // ---------------------------------------------------------------- SED-003 CA02 : les supprimees, sur demande.
        var (_, sansSuppr) = await Liste(http);
        var (_, avecSuppr) = await Liste(http, "?supprimees=true");
        var vueSuppr = avecSuppr?.Documents.FirstOrDefault(d => d.Supprimee && d.IdEdition == e1);
        exiger(sansSuppr?.Documents.All(d => d.IdEdition != e1) == true && vueSuppr is { AuteurSuppression: Agent, Libelle: "Certificat du banc" }
               && vueSuppr.DateSuppression?.Date == jour && vueSuppr.MotifNonSupprimable is null,
            $"SED-003 CA02 : « Inclure les supprimées » montre l'édition supprimée, son auteur et sa date ; sans la case, elle n'y est pas ({Ids(avecSuppr)})");

        // ---------------------------------------------------------------- SED-003 CA07 : restaurer.
        var (sRest, rRest) = await Poster(http, RoutesEditionsSuivi.Restaurer, new DocumentSuivi(e1));
        var r1Id = int.Parse(rRest?.Ids.FirstOrDefault() ?? "0", CultureInfo.InvariantCulture);
        exiger(sRest == HttpStatusCode.OK && await ColonneAsync(b, r1Id, "DMNED_LIBELLE_DOCUMENT") == "Certificat du banc"
               && await ColonneAsync(b, r1Id, "DMNED_NUM_DOCUMENT_EDITION") == docE1 && await ColonneAsync(b, r1Id, "DMNED_UTILISATEUR") == Agent
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.DEMANDE_EDITION_SUPPRIMEE WHERE DMNES_ID_DMNED = @id", ("@id", e1)) == "0"
               && await DernierJournalAsync(b) == $"a cree|Documents produits|{r1Id}|demande",
            $"SED-003 CA07 : l'édition supprimée revient ({r1Id}), son document et ses valeurs, sa ligne retirée des supprimées, au journal (« {rRest?.Message} »)");
        var (sDeux, rDeux) = await Poster(http, RoutesEditionsSuivi.Restaurer, new DocumentSuivi(e1));
        var (_, apresRestauration) = await Liste(http, "?supprimees=true");
        exiger(sDeux == HttpStatusCode.UnprocessableEntity && rDeux?.Message == $"Aucune édition supprimée ne porte l'identifiant {e1} dans la base du greffe."
               && apresRestauration?.Documents.FirstOrDefault(d => d.IdEdition == r1Id) is { Supprimee: false }
               && apresRestauration.Documents.All(d => !(d.Supprimee && d.IdEdition == e1)),
            $"SED-003 CA07 : restaurée, elle n'est plus parmi les supprimées et ne se restaure pas deux fois (« {rDeux?.Message} »)");

        // ---------------------------------------------------------------- Le pont de l'ecran : la liste et son mode.
        var vue = await EcranDocumentsProduits.LireAsync(client, Greffe, new CriteresDocumentsVue(null, "coffre", null, null, null, false, false));
        var vueRefusee = await EcranDocumentsProduits.LireAsync(Pont(app, Lecteur), Greffe, null);
        exiger(vue is { Mode: EcranDocumentsProduits.Serveur } && vue.Documents.Select(d => d.IdEdition).SequenceEqual([n4, e2]) && vueRefusee.Mode == "refuse"
               && (vueRefusee.Message ?? "").Contains("POOL_EDIT", StringComparison.Ordinal),
            $"SED-003 CA01 : le pont de l'écran lit la liste filtrée (mode {vue.Mode}) ; sans POOL_EDIT, il dit le refus (« {vueRefusee.Message} »)");
    }

    /// <summary>Les identifiants lus, hors supprimees.</summary>
    private static string SansSupprimees(DocumentsProduits? lus) => lus is null ? "" : string.Join(",", lus.Documents.Where(d => !d.Supprimee).Select(d => d.IdEdition));
}
