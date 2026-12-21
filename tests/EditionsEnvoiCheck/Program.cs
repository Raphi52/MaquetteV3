using System.Globalization;
using System.IO;
using System.IO.Compression;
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
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;
using static EditionsMoteurCheck.MaquetteBanc;

// fix-ok: lot 14 (SED-008), banc neuf ; retouches sur causes mesurees : le nom affiche de l'agent du banc (« Envoi BANC ») ; la liste
// « Documents produits » en 500, lue dans soc.ErreurTechnique (« Invalid object name 'v2.GROUPE_IMPRESSION' », puis « Invalid column name
// 'DMNED_NOM_COFFRE_FORT' ») : tables et colonnes du banc du lot 12 ajoutees ; EnvoiDocument renomme EnvoiParCourriel (CS0104).

// ============================================================ LE BANC DE L'ENVOI DES DOCUMENTS PAR COURRIEL (lot 14 du plan-78e3a1ea, 21/12/2026)
// SED-008 (envoyer un document produit par courriel et relancer les envois en echec), R\carnet\socle-editions.json. Un controle par critere, qui
// cite son id ; la numerotation des criteres est celle du compte rendu du lot (le carnet n'est pas sur ce poste) : a recaler sur le carnet
// (docs/reconstruction/editions-envoi.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'envoi etait faux :
//   - le document envoye est le PDF que le MOTEUR COMMUN a produit : son lien, dans le courriel range par le canal simule, mene a un PDF qui porte
//     le texte de la maquette fusionnee (« PIECE DOCUMENT A GREFFE ») -- un document oublie, faux ou non produit se lit ;
//   - le CANAL EN PANNE (la boite de depot remplacee par un fichier : le depot leve IOException) : l'envoi doit rester en erreur, jamais date
//     (CONTRE-EPREUVE du lot : l'echec enregistre comme un succes rend SED-008 CA05 rouge), puis repartir une fois le canal repare et l'envoi
//     relance ;
//   - six envois en echec aux dates et compteurs choisis : seuls deux doivent etre remis en file par la relance automatique ;
//   - une file de six courriels dont un seul est a envoyer ; trois courriels identiques sur deux documents : un seul courriel, deux liens ;
//   - l'agent sans la fonction POOL_EDIT : enverrait, relancerait ou annulerait sans droit.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 960 000 et plus.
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
Console.WriteLine($"EditionsEnvoiCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9384", Agent = "banc.envoi", Lecteur = "banc.lecteur";
    private const int Demande = 3960501;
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

    /// <summary>Les deux bases, le greffe au catalogue, ses agents (POOL_EDIT, ou aucune fonction), les tables V2 des editions et de la file des
    /// courriels (DEMANDE_EDITION_EMAIL aux colonnes de RIG_DEV, lues le 21/12/2026), deux modeles, trois listes de diffusion.</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdEnvoiCommune");
        var greffe = await BaseJetable.CreerAsync("EdEnvoiGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EDI', N'Éditions');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_ENVOI', 'Banc de l''envoi'), ('BANC_LECTURE', 'Banc : sans les fonctions');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Envoi', 'BENV'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = @a THEN 'BANC_ENVOI' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'POOL_EDIT') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('POOL_EDIT', 'Pool d''édition lot 2', 'DLL');
            -- Le traitement des demandes du banc : du registre (Domaine & 2), comme l'alerte d'accueil 252 le demande (LectureAlertes).
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Domaine) VALUES ('EDIT_BANC', 'Banc : éditions', 'DLL', 2);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_ENVOI', 'POOL_EDIT');
            INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur, Copie, Lot1, Lot2, LibelleEcran, SignatureActive, Signature)
            VALUES ('DOC_BANC', 'Votre document du greffe', 'Bonjour,|veuillez trouver votre document.|$PieceJointe$', 0, 'greffe@banc.example',
                    'archives@banc.example', 1, 1, 'Document du banc', 1, 'Le greffe du banc'),
                   ('DOC_SANS', 'Sans signature', 'Votre pièce.|$PieceJointe$', 0, 'greffe@banc.example', NULL, 1, 1, 'Sans signature', 0, NULL);
            INSERT INTO soc.ListeDiffusion (Code, Libelle, Adresses, Rcs, Judiciaire, Prive, Actif) VALUES
                ('MANDATAIRES', 'Mandataires', 'm1@etude.example;m2@etude.example', 0, 1, '*', 1),
                ('INACTIVE', 'Liste désactivée', 'inactive@etude.example', 0, 1, '*', 0),
                ('RCS_SEULE', 'Liste du registre', 'rcs@etude.example', 1, 0, '*', 1);
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc de l'envoi"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await Executer(greffe.Connexion, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3960001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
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
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_CODE_PROSS varchar(20) NULL,
                DMND_ID_DSRCS int NULL, DMND_NUM_INDICATIF varchar(14) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL);
            CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY, INFDS_ID_ADRBS int NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3960401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(40) NULL, DMNED_NUM_ORDRE_GROUPE int NULL,
                DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_ID_INFDS int NULL, DMNED_DATE_CREATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_ENVOI_AU_COFFRE bit NULL, DMNED_ENVOI_PAR_MAIL bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL,
                DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(max) NULL, DMNED_EMAIL_SUJET varchar(200) NULL, DMNED_EMAIL_CORPS varchar(4000) NULL,
                DMNED_ID_EMAIL_ENVOYE int NULL,
                -- Ce que la liste « Documents produits » et son verdict de suppression lisent en plus (le banc du lot 12, EditionsSuiviCheck).
                DMNED_MODE_ENVOI int NULL, DMNED_NOM_COFFRE_FORT varchar(255) NULL, DMNED_CODE_CFECP varchar(20) NULL,
                DMNED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL, DMNED_TYPE_DOCUMENT varchar(10) NULL, DMNED_NUM_LRAR varchar(50) NULL,
                DMNED_ID_DMNED_REEDITEE int NULL, DMNED_DATE_PRE_EMISSION datetime NULL, DMNED_DATE_PRE_GENERATION datetime NULL,
                DMNED_INTERLOCUTEUR varchar(50) NULL, DMNED_ETAT_EMISSION varchar(5) NULL, DMNED_PLIEUSE_DATE_IMPRESSION datetime NULL,
                DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT datetime NULL, DMNED_PLIEUSE_DATE_REMISE datetime NULL);
            -- La file des courriels d'edition, colonnes et types de RIG_DEV (DEMANDE_EDITION_EMAIL, lue le 21/12/2026 ; la base V3 de dev les a
            -- toutes, sans le DEFAULT de DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE).
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3960601, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NULL,
                DMEEE_TYPE varchar(40) NULL, DMEEE_SUJET varchar(200) NULL, DMEEE_CORPS varchar(4000) NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_RETRY int NULL, DMEEE_DATE_RETRY datetime NULL,
                DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL, DMEEE_DATE_ANNULATION datetime NULL, DMEEE_AUTEUR_ANNULATION varchar(50) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL_RETRY (DMEER_ID_DMEER int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMEER_ID_DMEEE int NOT NULL,
                DMEER_DATE_ENVOI datetime NULL, DMEER_EMAIL varchar(128) NULL, DMEER_ERREUR varchar(max) NULL, DMEER_DATE_CREATION datetime NULL,
                DMEER_IS_A_RENVOYER bit NOT NULL);
            -- Ce que le verdict de suppression de la liste « Documents produits » lit (lot 12 : les tables de son banc, EditionsSuiviCheck).
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(50) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DETD_ID_DMNED int NOT NULL,
                DETD_SIREN varchar(9) NULL, DETD_IDENUM_ID varchar(50) NULL);
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, GEIDEDE_ID_DMNED int NOT NULL);
            CREATE TABLE v2.DEMAT_CFEC (CFEC_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CFEC_GUID_DOCUMENT uniqueidentifier NULL);
            CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY, LRARI_TYPE_DATE varchar(20) NULL, LRARI_DATE_RECEPTION datetime NULL);
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du banc|Palais du banc', 'GREFFE DU BANC', 'GREFFE DU BANC', 'Palais du banc - 38000 GRENOBLE',
                '04.00.00.00.00', '04.00.00.00.01', 'Palais du banc');
            INSERT INTO v2.CODE_GREFFE VALUES ('9384', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            INSERT INTO v2.DEMANDE VALUES (3960501, 'D2635500001', 'EDIT_BANC', NULL, '2021B09601', 'banc.envoi');
            """);
        return new Bases(commune, greffe);
    }

    private static async Task<WebApplication> ServeurAsync(Bases b, string depot, string liens)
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
            // Le canal simule (hors production : la boite de depot de SOC-006) et le dossier ou les documents sont publies.
            s.Configuration["Courriels:Depot"] = depot;
            s.Configuration["EnvoiDocuments:Liens"] = liens;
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

    private static async Task<string> RangerAsync(Bases b, byte[] contenu, string extension, string reference)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, @x, @f, @nom, @r, 'banc', SYSDATETIME())
            """, ("@n", numero), ("@x", extension), ("@f", Zip($"{numero}.{extension}", contenu)), ("@nom", $"{numero}.{extension}"), ("@r", reference));
        return numero;
    }

    private static string Flux(string valeur) => $"""
        <?xml version="1.0" encoding="ISO-8859-1"?>
        <DOCUMENT LIBELLE="BANC"><ETAPE LIBELLE="Affichage PC"><OPERATION LIBELLE="Infos PC"><ULT LIBELLE="Nom Affaire" VALEUR="{valeur}"/></OPERATION></ETAPE></DOCUMENT>
        """;

    /// <summary>Une edition a produire (phase C), son flux dans la GED, le modele et l'adresse de son courriel ; rend son id.</summary>
    private static async Task<int> EditionAsync(Bases b, string libelle, string contenu, string? modele, string? adresse)
    {
        var flux = await RangerAsync(b, Encoding.Latin1.GetBytes(Flux(contenu)), "xml", "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX");
        return int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_MAQUETTE, DMNED_TYPE_GENERATION,
                DMNED_NUM_DOCUMENT_FLUX, DMNED_DESIGNATION_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_IMPRESSION, DMNED_AFF_AVANT_IMPRESSION,
                DMNED_CODE_PROCESSUS, DMNED_TYPE_PAPIER, DMNED_NOMBRE_EXEMPLAIRE, DMNED_DATE_CREATION, DMNED_UTILISATEUR, DMNED_ENVOI_AU_COFFRE,
                DMNED_ENVOI_PAR_MAIL, DMNED_EMAIL_TYPE, DMNED_ADRESSE_MAIL_DESTINATAIRE)
            OUTPUT INSERTED.DMNED_ID_DMNED
            VALUES (@d, 'C', @l, 'BANC_PIECE', 'FUSION_RIG', @f, 'Maître Jean MANDATAIRE', '1 rue du Banc|38000 GRENOBLE', 0, 0, 'EDIT_BANC', 'NORMAL', 1,
                SYSDATETIME(), @u, 0, @mail, @m, @a)
            """, ("@d", Demande), ("@l", libelle), ("@f", flux), ("@u", Agent), ("@mail", modele is not null), ("@m", modele), ("@a", adresse)),
            CultureInfo.InvariantCulture);
    }

    /// <summary>Une ligne de la file posee par le banc (dates du poste : le SQL Server de Docker compte en UTC).</summary>
    private static async Task<int> LigneAsync(Bases b, int edition, string to, DateTime creee, string sujet = "Votre document du greffe",
                                              string? erreur = null, DateTime? envoyee = null, int? relances = null, DateTime? relanceLe = null,
                                              DateTime? annulee = null, string corps = "Bonjour,|veuillez trouver votre document.|$PieceJointe$")
        => int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMNED, DMEEE_TYPE, DMEEE_SUJET, DMEEE_CORPS, DMEEE_FROM, DMEEE_COPY_TO, DMEEE_CORPS_HTML, DMEEE_TO,
                DMEEE_DATE_CREATION, DMEEE_DATE_ENVOI, DMEEE_ERREUR, DMEEE_RETRY, DMEEE_DATE_RETRY, DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE, DMEEE_DATE_ANNULATION)
            OUTPUT INSERTED.DMEEE_ID_DMEEE
            VALUES (@e, 'DOC_SANS', @s, @c, 'greffe@banc.example', NULL, 0, @to, @creee, @envoyee, @err, @n, @r, 0, @ann)
            """, ("@e", edition), ("@s", sujet), ("@c", corps), ("@to", to), ("@creee", creee), ("@envoyee", envoyee), ("@err", erreur), ("@n", relances),
            ("@r", relanceLe), ("@ann", annulee)), CultureInfo.InvariantCulture);

    private static Task<string> Ligne(Bases b, int id, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT ISNULL(CONVERT(varchar(1000), {colonne}, 126), '') FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_ID_DMEEE = @id", ("@id", id));

    private static Task<string> DerniereLigne(Bases b, int edition, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT TOP (1) ISNULL(CONVERT(varchar(1000), {colonne}, 126), '') FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_ID_DMNED = @e ORDER BY DMEEE_ID_DMEEE DESC", ("@e", edition));

    private static Task<string> ColonneEdition(Bases b, int id, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT ISNULL(CONVERT(varchar(1000), {colonne}), '') FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ("@id", id));

    /// <summary>Ce qu'un geste change : la file, les editions (phase, adresse, envoi), les liens edition ↔ courriel, les courriels, le journal.</summary>
    private static Task<string> EtatAsync(Bases b) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT((SELECT STRING_AGG(CONCAT(DMEEE_ID_DMEEE, ':', DMEEE_TO, ':', CONVERT(varchar(30), DMEEE_DATE_ENVOI, 126), ':', DMEEE_ERREUR, ':',
                                                 CONVERT(varchar(30), DMEEE_DATE_ANNULATION, 126)), ',') WITHIN GROUP (ORDER BY DMEEE_ID_DMEEE) FROM v2.DEMANDE_EDITION_EMAIL), ' / ',
                      (SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, ':', DMNED_PHASE_TRAITEMENT, ':', DMNED_ADRESSE_MAIL_DESTINATAIRE, ':', DMNED_ENVOI_PAR_MAIL), ',')
                       WITHIN GROUP (ORDER BY DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION), ' / ',
                      (SELECT COUNT(*) FROM sed.CourrielDocument), ' / ', (SELECT COUNT(*) FROM soc.CourrielEnvoye), ' / ', (SELECT COUNT(*) FROM soc.Journal))
        """);

    private static Task<string> DernierJournalAsync(Bases b) => Valeur(b.Greffe.Connexion,
        "SELECT TOP (1) CONCAT(Verbe, '|', Ecran, '|', IdObjet, '|', Famille) FROM soc.Journal ORDER BY Id DESC");

    private static async Task<(HttpStatusCode Statut, ResultatGeste? R)> Poster<T>(HttpClient http, string route, T corps)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEnvoiDocuments.Pour(route, Greffe), corps, Json);
        var texte = await reponse.Content.ReadAsStringAsync();
        ResultatGeste? r = null;
        try { r = JsonSerializer.Deserialize<ResultatGeste>(texte, Json); } catch (JsonException) { }
        return (reponse.StatusCode, r);
    }

    private static async Task<(HttpStatusCode Statut, PassageEnvoi? Bilan)> Passer(HttpClient http)
    {
        var reponse = await http.PostAsync(RoutesEnvoiDocuments.Pour(RoutesEnvoiDocuments.Passage, Greffe), null);
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<PassageEnvoi>(Json) : null);
    }

    /// <summary>Le message d'un refus (422) ; « (pas un refus : …) » sinon.</summary>
    private static async Task<string> Refus(HttpClient http, string route, EnvoiParCourriel corps)
        => await Poster(http, route, corps) is (HttpStatusCode.UnprocessableEntity, { } r) ? r.Message : "(pas un refus)";

    // ------------------------------------------------------------------ le courriel range par le canal simule

    /// <summary>Un courriel de la boite de depot : ses en-tetes (mots encodes decodes) et son corps decode (base64 ou quoted-printable).</summary>
    private sealed record Courriel(string Fichier, string Entetes, string Corps)
    {
        public string Entete(string nom) => Regex.Match(Entetes, "^" + Regex.Escape(nom) + @":\s*(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
        public string[] Receveurs => [.. Regex.Matches(Entetes, @"^X-Receiver:\s*(.*)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value.Trim())];
        public string[] Liens => [.. Regex.Matches(Corps, @"href=['""]([^'""]+)['""]").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))];
    }

    private static Courriel LireCourriel(string fichier)
    {
        var texte = File.ReadAllText(fichier).Replace("\r\n", "\n", StringComparison.Ordinal);
        var coupure = texte.IndexOf("\n\n", StringComparison.Ordinal);
        var entetes = Regex.Replace(texte[..coupure], @"\n[ \t]+", " ");    // en-tetes replies
        var corps = texte[(coupure + 2)..];
        entetes = Regex.Replace(entetes, @"=\?utf-8\?(B|Q)\?([^?]*)\?=", m => m.Groups[1].Value.Equals("B", StringComparison.OrdinalIgnoreCase)
            ? Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[2].Value))
            : QuotedPrintable(m.Groups[2].Value.Replace('_', ' ')), RegexOptions.IgnoreCase);
        var codage = Regex.Match(entetes, @"^Content-Transfer-Encoding:\s*(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Groups[1].Value.ToLowerInvariant();
        corps = codage switch
        {
            "base64" => Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(corps, @"\s", ""))),
            "quoted-printable" => QuotedPrintable(corps.Replace("=\n", "", StringComparison.Ordinal)),
            _ => corps,
        };
        return new Courriel(fichier, entetes, corps);
    }

    private static string QuotedPrintable(string texte)
    {
        var octets = new List<byte>();
        for (var i = 0; i < texte.Length; i++)
            if (texte[i] == '=' && i + 2 < texte.Length && Uri.IsHexDigit(texte[i + 1]) && Uri.IsHexDigit(texte[i + 2]))
            { octets.Add(Convert.ToByte(texte.Substring(i + 1, 2), 16)); i += 2; }
            else octets.AddRange(Encoding.UTF8.GetBytes(texte[i].ToString()));
        return Encoding.UTF8.GetString([.. octets]);
    }

    private static string[] Depots(string depot) => Directory.Exists(depot) ? [.. Directory.GetFiles(depot, "*.eml")] : [];

    /// <summary>Le texte d'un PDF, ses lettres dans l'ordre du flux, sans blancs (comme les bancs des lots 12 et 13).</summary>
    private static string TextePdf(string chemin)
    {
        using var l = PdfDocument.Open(File.ReadAllBytes(chemin));
        return string.Concat(l.GetPages().Select(p => string.Concat(p.Letters.Select(x => x.Value)))).Replace(" ", "", StringComparison.Ordinal);
    }

    private static async Task<int?> Alerte252(Bases b)
    {
        await using var cn = new SqlConnection(b.Greffe.Connexion);
        await cn.OpenAsync();
        var lues = await LectureAlertes.LireAsync(cn, Greffe, CancellationToken.None);
        return lues.Comptes.FirstOrDefault(c => c.Code == 252)?.Nombre;
    }

    /// <summary>Le canal simule EN PANNE : la boite de depot est un fichier, le depot d'un courriel leve IOException (RemiseCourriel.DeposerAsync).</summary>
    private static void CanalEnPanne(string depot)
    {
        if (Directory.Exists(depot)) Directory.Delete(depot, recursive: true);
        File.WriteAllText(depot, "la boite de depot est indisponible");
    }

    private static void CanalRepare(string depot)
    {
        if (File.Exists(depot)) File.Delete(depot);
        Directory.CreateDirectory(depot);
    }

    // ================================================================ LE BANC
    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        await using var b = await PreparerAsync(RacineDepot());
        var dossier = Path.Combine(Path.GetTempPath(), "EdEnvoiBanc-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dossier);
        try { await JouerAsync(b, dossier, exiger); }
        finally { if (Directory.Exists(dossier)) Directory.Delete(dossier, recursive: true); }
    }

    private static async Task JouerAsync(Bases b, string dossier, Action<bool, string> exiger)
    {
        var depot = Path.Combine(dossier, "depot");
        var liens = Path.Combine(dossier, "liens");
        CanalRepare(depot);
        // La maquette : « PIECE » puis le nom lu dans le flux, puis « GREFFE ».
        var docx = Docx(P(T("PIECE ") + Champ("TableStart:Affichage_PC") + Champ("TableStart:Infos_PC") + Champ("AffichagePC-InfosPC-NomAffaire")
                          + Champ("TableEnd:Infos_PC") + Champ("TableEnd:Affichage_PC") + T(" GREFFE")),
                        P(T("ENVOI ENTETE")), P(T("ENVOI ENTETE")), P(T("Page ") + Page("PAGE")));
        var numeroDocx = await RangerAsync(b, docx, "docx", "MAQUETTE.MQTT_NUM_DOCUMENT_DOCX");
        await Executer(b.Greffe.Connexion, "INSERT INTO v2.MAQUETTE VALUES ('BANC_PIECE', 'Banc : une pièce', @n)", ("@n", numeroDocx));

        await using var app = await ServeurAsync(b, depot, liens);
        using var http = Client(app, Agent);
        using var lecteur = Client(app, Lecteur);
        var pont = Pont(app, Agent);

        // Les documents : produits par le MOTEUR COMMUN du lot 1 (route de production, POOL_EDIT), comme a la validation (SED-002).
        var eA = await EditionAsync(b, "Certificat A", "DOCUMENT A", "DOC_BANC", "client@etude.example");
        var eB = await EditionAsync(b, "Avis B", "DOCUMENT B", "DOC_BANC", "MANDATAIRES; INACTIVE ;RCS_SEULE;direct@etude.example");
        var eC = await EditionAsync(b, "Lettre C", "DOCUMENT C", "DOC_BANC", "jean.dupont@@etude");
        var eD = await EditionAsync(b, "Ordonnance D", "DOCUMENT D", "DOC_BANC", "avocat@etude.example");
        var eSansModele = await EditionAsync(b, "Sans modèle", "DOCUMENT S", null, "client@etude.example");
        var eModeleInconnu = await EditionAsync(b, "Modèle inconnu", "DOCUMENT M", "INCONNU", "client@etude.example");
        var eSansAdresse = await EditionAsync(b, "Sans adresse", "DOCUMENT N", "DOC_BANC", null);
        var eF = await EditionAsync(b, "Pièce F", "DOCUMENT F", "DOC_SANS", "f@etude.example");
        var eF2 = await EditionAsync(b, "Pièce F2", "DOCUMENT F2", "DOC_SANS", "f@etude.example");
        var eG1 = await EditionAsync(b, "Pièce G1", "DOCUMENT G1", "DOC_SANS", "groupe@etude.example");
        var eG2 = await EditionAsync(b, "Pièce G2", "DOCUMENT G2", "DOC_SANS", "groupe@etude.example");
        var eH = await EditionAsync(b, "Pièce H", "DOCUMENT H", "DOC_BANC", "pont@etude.example");
        var eNonProduite = await EditionAsync(b, "Non produite", "DOCUMENT X", "DOC_BANC", "client@etude.example");
        var aProduire = new[] { eA, eB, eC, eD, eSansModele, eModeleInconnu, eSansAdresse, eF, eF2, eG1, eG2, eH };
        var production = await http.PostAsJsonAsync(RoutesEditions.ProduirePour(Greffe), new DemandeProduction(aProduire), Json);
        var produites = await Valeur(b.Greffe.Connexion,
            $"SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_DOCUMENT_EDITION IS NOT NULL AND DMNED_PHASE_TRAITEMENT = 'E' AND DMNED_ID_DMNED IN ({string.Join(",", aProduire)})");
        if (!production.IsSuccessStatusCode || produites != aProduire.Length.ToString(CultureInfo.InvariantCulture))
            throw new InvalidOperationException($"Le moteur commun n'a pas produit les documents du banc ({(int)production.StatusCode}, {produites}/{aProduire.Length}) : {await production.Content.ReadAsStringAsync()}");

        // ================================================================ SED-008 CA11 (droits) : sans POOL_EDIT, rien.
        var etat0 = await EtatAsync(b);
        var (envoyerSansDroit, _) = await Poster(lecteur, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eA));
        var (relancerSansDroit, _) = await Poster(lecteur, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eA));
        var (annulerSansDroit, _) = await Poster(lecteur, RoutesEnvoiDocuments.Annuler, new EnvoiParCourriel(eA));
        var (passageSansDroit, _) = await Passer(lecteur);
        exiger(envoyerSansDroit == HttpStatusCode.Forbidden && relancerSansDroit == HttpStatusCode.Forbidden && annulerSansDroit == HttpStatusCode.Forbidden
               && passageSansDroit == HttpStatusCode.Forbidden && await EtatAsync(b) == etat0 && Depots(depot).Length == 0,
            $"SED-008 CA11 : sans la fonction POOL_EDIT, envoyer, relancer, annuler et passer la file rendent 403 ; rien n'est écrit ni envoyé ({(int)envoyerSansDroit}, {(int)relancerSansDroit}, {(int)annulerSansDroit}, {(int)passageSansDroit})");

        // ================================================================ SED-008 CA03 : les refus, rien d'ecrit ni d'envoye.
        var mNonProduit = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eNonProduite));
        var mSansModele = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eSansModele));
        var mModeleInconnu = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eModeleInconnu));
        var mSansAdresse = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eSansAdresse));
        var mInconnue = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(3969999));
        exiger(mNonProduit == MessagesEnvoiDocuments.NonProduit("Non produite") && mSansModele == MessagesEnvoiDocuments.SansModele("Sans modèle")
               && mModeleInconnu == "Le modèle d'email INCONNU n'existe pas" && mSansAdresse == MessagesEnvoiDocuments.SansAdresse("Sans adresse")
               && mInconnue == MessagesEnvoiDocuments.Inconnue(3969999) && await EtatAsync(b) == etat0 && Depots(depot).Length == 0,
            $"SED-008 CA03 : un document non produit, sans modèle de courriel, au modèle inconnu du greffe (au mot près de RIG v2), sans adresse, ou inconnu ne s'envoie pas ; rien n'est écrit ni envoyé ({mNonProduit} | {mModeleInconnu} | {mSansAdresse})");

        // ================================================================ SED-008 CA01 : envoyer un document produit, par le canal simule.
        var (stA, rA) = await Poster(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eA));
        var emlA = Depots(depot);
        var courrielA = emlA.Length == 1 ? LireCourriel(emlA[0]) : null;
        var lienA = courrielA?.Liens.FirstOrDefault(l => l.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) ?? "";
        var pdfA = lienA.Length > 0 && File.Exists(new Uri(lienA).LocalPath) ? TextePdf(new Uri(lienA).LocalPath) : "";
        exiger(stA == HttpStatusCode.OK && rA is { Fait: true, Avertissement: false } && rA.Message.Contains("est parti à client@etude.example", StringComparison.Ordinal)
               && rA.Message.Contains("boîte de dépôt", StringComparison.Ordinal) && courrielA is not null
               && courrielA.Entete("From").Contains("greffe@banc.example", StringComparison.Ordinal) && courrielA.Entete("To").Contains("client@etude.example", StringComparison.Ordinal)
               && courrielA.Entete("Subject") == "Votre document du greffe" && courrielA.Receveurs.Contains("archives@banc.example")
               && courrielA.Corps.Contains("veuillez trouver votre document.", StringComparison.Ordinal) && courrielA.Corps.Contains("Le greffe du banc", StringComparison.Ordinal)
               && pdfA.Contains("PIECEDOCUMENTAGREFFE", StringComparison.Ordinal),
            $"SED-008 CA01 : « Envoyer par courriel » : le courriel part par le canal simulé (un .eml dans la boîte de dépôt), au modèle de l'édition -- objet, texte et signature, expéditeur, copie cachée -- au destinataire de l'édition ; son lien mène au PDF que le moteur commun a produit ({rA?.Message} ; {courrielA?.Entete("Subject")} ; {(pdfA.Length > 40 ? pdfA[..40] : pdfA)})");

        // ================================================================ SED-008 CA02 : ce que l'envoi laisse.
        var ligneA = await DerniereLigne(b, eA, "DMEEE_ID_DMEEE");
        var idCourrielA = await Valeur(b.Greffe.Connexion, "SELECT TOP (1) Id FROM soc.CourrielEnvoye ORDER BY Id DESC");
        var lienEnBase = await Valeur(b.Greffe.Connexion, "SELECT CONCAT(IdCourriel, '|', IdLigneCourriel, '|', Lien, '|', Agent) FROM sed.CourrielDocument WHERE IdEdition = @e", ("@e", eA));
        var traceA = await Valeur(b.Greffe.Connexion, """
            SELECT STRING_AGG(Etape, ',') WITHIN GROUP (ORDER BY Id) FROM soc.TraceEnvoi WHERE IdsLignesEdition = @e AND Mode = 'MANUEL'
            """, ("@e", eA.ToString(CultureInfo.InvariantCulture)));
        exiger(await DerniereLigne(b, eA, "DMEEE_DATE_ENVOI") != "" && await DerniereLigne(b, eA, "DMEEE_ERREUR") == ""
               && await DerniereLigne(b, eA, "DMEEE_TYPE") == "DOC_BANC" && await DerniereLigne(b, eA, "DMEEE_TO") == "client@etude.example"
               && await ColonneEdition(b, eA, "DMNED_ENVOI_PAR_MAIL") == "0" && await ColonneEdition(b, eA, "DMNED_PHASE_TRAITEMENT") == "E"
               && lienEnBase.StartsWith($"{idCourrielA}|{ligneA}|{lienA}|", StringComparison.Ordinal) && !lienEnBase.EndsWith('|')
               && traceA == "PREPARATION_EMAIL,EMAIL_SEND_DEBUT,SMTP_IGNORE_DEV,EMAIL_SEND_SUCCES,EMAIL_ENVOYE"
               && await DernierJournalAsync(b) == $"a cree|Documents produits|{eA}|demande",
            $"SED-008 CA02 : après l'envoi, la ligne de courriel est datée sans erreur, l'édition n'attend plus d'envoi, le courriel parti est lié à l'édition (sed.CourrielDocument), la trace cite l'édition à chaque étape, le geste est au journal ({lienEnBase} ; {traceA})");

        // ================================================================ SED-008 CA04 : listes de diffusion, adresses mal formees.
        var (stB, rB) = await Poster(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eB));
        var destB = await Valeur(b.Greffe.Connexion, "SELECT TOP (1) Destinataires FROM soc.CourrielEnvoye ORDER BY Id DESC");
        var emlB = Depots(depot).Except(emlA).ToArray();
        var etatAvantC = Depots(depot).Length;
        var (stC, rC) = await Poster(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eC));
        exiger(stB == HttpStatusCode.OK && rB is { Fait: true, Avertissement: false } && destB == "m1@etude.example;m2@etude.example;direct@etude.example"
               && emlB.Length == 1 && LireCourriel(emlB[0]).Receveurs.Intersect(["m1@etude.example", "m2@etude.example", "direct@etude.example"]).Count() == 3
               && !LireCourriel(emlB[0]).Receveurs.Any(r => r.Contains("inactive", StringComparison.Ordinal) || r.Contains("rcs@", StringComparison.Ordinal))
               && stC == HttpStatusCode.OK && rC is { Fait: true, Avertissement: true }
               && await DerniereLigne(b, eC, "DMEEE_ERREUR") == "Adresse(s) mail invalide(s) : jean.dupont@@etude" && await DerniereLigne(b, eC, "DMEEE_DATE_ENVOI") == ""
               && Depots(depot).Length == etatAvantC,
            $"SED-008 CA04 : une liste de diffusion active et judiciaire est remplacée par ses adresses, une liste désactivée ou du seul registre est retirée ; une adresse mal formée ne part pas, la ligne garde « Adresse(s) mail invalide(s) : … » ({destB} | {rC?.Message})");
        // La ligne a l'adresse mal formee vieillit de dix jours : hors de la relance automatique, elle ne se mele pas aux passages qui suivent.
        await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION_EMAIL SET DMEEE_DATE_CREATION = @c WHERE DMEEE_ID_DMNED = @e",
                       ("@c", DateTime.Now.AddDays(-10)), ("@e", eC));

        // ================================================================ SED-008 CA05 : le canal en panne (CONTRE-EPREUVE du lot).
        var alerteAvant = await Alerte252(b);
        CanalEnPanne(depot);
        var (stD, rD) = await Poster(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eD));
        var erreurD = await DerniereLigne(b, eD, "DMEEE_ERREUR");
        var traceD = await Valeur(b.Greffe.Connexion, """
            SELECT STRING_AGG(Etape, ',') WITHIN GROUP (ORDER BY Id) FROM soc.TraceEnvoi WHERE IdsLignesEdition = @e
            """, ("@e", eD.ToString(CultureInfo.InvariantCulture)));
        var alerteApresEchec = await Alerte252(b);
        exiger(stD == HttpStatusCode.OK && rD is { Fait: true, Avertissement: true } && rD.Message.Contains("n'est pas parti", StringComparison.Ordinal)
               && erreurD.StartsWith("Envoie Mail : ", StringComparison.Ordinal) && await DerniereLigne(b, eD, "DMEEE_DATE_ENVOI") == ""
               && await ColonneEdition(b, eD, "DMNED_PHASE_TRAITEMENT") == "E"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM sed.CourrielDocument WHERE IdEdition = @e", ("@e", eD)) == "0"
               && traceD == "PREPARATION_EMAIL,EMAIL_SEND_DEBUT,EMAIL_SEND_ERREUR" && alerteApresEchec == (alerteAvant ?? 0) + 1,
            $"SED-008 CA05 : le canal en panne (dépôt impossible) : le courriel n'est pas parti, la ligne garde l'erreur et n'est pas datée, l'édition garde sa phase, aucun lien ; la trace dit l'erreur ; l'accueil compte l'envoi en erreur (alerte 252 : {alerteAvant} -> {alerteApresEchec}) ({erreurD})");

        // ================================================================ SED-008 CA11 (ecran) : le pont lit l'etat et les motifs du serveur.
        var vue = await EcranDocumentsProduits.LireAsync(pont, Greffe, null);
        var vA = vue.Documents.FirstOrDefault(d => d.IdEdition == eA)?.Courriel;
        var vD = vue.Documents.FirstOrDefault(d => d.IdEdition == eD)?.Courriel;
        var vSans = vue.Documents.FirstOrDefault(d => d.IdEdition == eSansModele)?.Courriel;
        exiger(vue.Mode == "serveur" && vA is { Etat: EtatsCourrielDocument.Envoye, MotifNonEnvoyable: null, MotifNonRelancable: MessagesEnvoiDocuments.NonRelancable,
                                                 MotifNonAnnulable: MessagesEnvoiDocuments.DejaParti } && vA.Libelle.EndsWith("à client@etude.example", StringComparison.Ordinal)
               && vA.Libelle.StartsWith("Envoyé le ", StringComparison.Ordinal)
               && vD is { Etat: EtatsCourrielDocument.Erreur, MotifNonRelancable: null, MotifNonAnnulable: null } && vD.MotifNonEnvoyable == MessagesEnvoiDocuments.EnErreur("Ordonnance D")
               && vD.Libelle == "En erreur : " + erreurD && vSans is { Etat: EtatsCourrielDocument.Aucun } && vSans.MotifNonEnvoyable == MessagesEnvoiDocuments.SansModele("Sans modèle"),
            $"SED-008 CA11 : l'écran « Documents produits » lit par son pont l'état du courriel de chaque document (envoyé le …, en erreur et pourquoi, aucun) et le motif de chacun des trois gestes grisés, ceux mêmes des gestes ({vue.Mode} {vue.Message} ; {vA?.Libelle} | {vD?.Libelle})");

        // ================================================================ SED-008 CA06 : relancer un envoi en echec.
        var etat6 = await EtatAsync(b);
        var mRelancerParti = await Refus(http, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eA));
        var mRelancerSans = await Refus(http, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eSansModele));
        var mAdresseFausse = await Refus(http, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eD, "faux@@etude"));
        var mEnvoyerEnErreur = await Refus(http, RoutesEnvoiDocuments.Envoyer, new EnvoiParCourriel(eD));
        exiger(mRelancerParti == "Cette édition ne peut être renvoyée par courriel" && mRelancerSans == "Cette édition ne peut être renvoyée par courriel"
               && mAdresseFausse == "Adresse(s) mail invalide(s) : faux@@etude" && mEnvoyerEnErreur == MessagesEnvoiDocuments.EnErreur("Ordonnance D")
               && await EtatAsync(b) == etat6,
            $"SED-008 CA06 : un courriel parti ou absent ne se relance pas (au mot près de RIG v2), une adresse corrigée mal formée est refusée, un courriel en erreur ne s'envoie pas : il se relance ; rien n'est écrit ({mRelancerParti} | {mAdresseFausse})");

        // L'edition en erreur de RIG v2 (phase EZ, EditionLot2EnvoieMail) : la relance la sort de l'erreur.
        await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = 'EZ' WHERE DMNED_ID_DMNED = @e", ("@e", eD));
        CanalRepare(depot);
        var (stR, rR) = await Poster(http, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eD, "corrige@etude.example"));
        var emlD = Depots(depot);
        var courrielD = emlD.Length == 1 ? LireCourriel(emlD[0]) : null;
        var alerteApresRelance = await Alerte252(b);
        exiger(stR == HttpStatusCode.OK && rR is { Fait: true, Avertissement: false } && rR.Message.Contains("est parti à corrige@etude.example", StringComparison.Ordinal)
               && courrielD is not null && courrielD.Entete("To").Contains("corrige@etude.example", StringComparison.Ordinal)
               && await DerniereLigne(b, eD, "DMEEE_DATE_ENVOI") != "" && await DerniereLigne(b, eD, "DMEEE_ERREUR") == ""
               && await DerniereLigne(b, eD, "DMEEE_TO") == "corrige@etude.example" && await ColonneEdition(b, eD, "DMNED_ADRESSE_MAIL_DESTINATAIRE") == "corrige@etude.example"
               && await ColonneEdition(b, eD, "DMNED_PHASE_TRAITEMENT") == "E" && await DernierJournalAsync(b) == $"a modifie|Documents produits|{eD}|demande"
               && alerteApresRelance == alerteAvant,
            $"SED-008 CA06 : le canal réparé, « Relancer l'envoi » à l'adresse corrigée : le courriel repart avec succès, la ligne est datée sans erreur, l'adresse est reportée sur l'édition, l'édition sort de l'erreur (EZ -> E), au journal ; l'alerte d'accueil retombe ({rR?.Message} ; alerte {alerteApresRelance})");

        // ================================================================ SED-008 CA07 : la relance automatique des envois en echec.
        var maintenant = DateTime.Now;
        var l1 = await LigneAsync(b, eF, "auto1@etude.example", maintenant.AddDays(-1), erreur: "Envoie Mail : panne");
        var l2 = await LigneAsync(b, eF, "auto2@etude.example", maintenant.AddDays(-1), erreur: "Envoie Mail : panne", relances: 3, relanceLe: maintenant.AddHours(-2));
        var l3 = await LigneAsync(b, eF, "auto3@etude.example", maintenant.AddDays(-1), erreur: "Envoie Mail : panne", relances: 1, relanceLe: maintenant.AddMinutes(-30));
        var l4 = await LigneAsync(b, eF, "auto4@etude.example", maintenant.AddDays(-2), erreur: "Envoie Mail : panne", relances: 9, relanceLe: maintenant.AddHours(-25));
        var l5 = await LigneAsync(b, eF, "auto5@etude.example", maintenant.AddDays(-1), erreur: "Envoie Mail : panne", annulee: maintenant.AddHours(-3));
        var l6 = await LigneAsync(b, eF, "auto6@etude.example", maintenant.AddDays(-10), erreur: "Envoie Mail : panne");
        // Sans les parametres du greffe : la relance est eteinte, la file passe quand meme (jumeau).
        var (stEteinte, eteinte) = await Passer(http);
        var l1Eteinte = await Ligne(b, l1, "DMEEE_ERREUR");
        await Executer(b.Greffe.Connexion, """
            INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_INT) VALUES ('NB_RETRY_ENVOI_MAIL', @g, 2), ('NB_JOUR_RETRY_ENVOI_MAIL', NULL, 5);
            """, ("@g", Greffe));
        var avantRelance = Depots(depot).Length;
        var (stRelance, relance) = await Passer(http);
        var etats7 = string.Join(",", await Task.WhenAll(new[] { l1, l2, l3, l4, l5, l6 }.Select(async l =>
            $"{(await Ligne(b, l, "DMEEE_DATE_ENVOI") != "" ? "parti" : await Ligne(b, l, "DMEEE_ERREUR") != "" ? "erreur" : "file")}:{await Ligne(b, l, "DMEEE_RETRY")}")));
        exiger(stEteinte == HttpStatusCode.OK && eteinte is { Relances: 0 } && eteinte.Messages.Any(m => m.Contains("Relance automatique éteinte", StringComparison.Ordinal))
               && l1Eteinte == "Envoie Mail : panne"
               && stRelance == HttpStatusCode.OK && relance is { Relances: 2 } && etats7 == "parti:1,erreur:3,erreur:1,parti:1,erreur:,erreur:"
               && await Ligne(b, l1, "DMEEE_DATE_RETRY") != "" && Depots(depot).Length == avantRelance + 2,
            $"SED-008 CA07 : la relance automatique (NB_RETRY_ENVOI_MAIL = 2, NB_JOUR_RETRY_ENVOI_MAIL = 5) remet en file l'envoi en échec jamais relancé et celui dont la dernière relance a plus d'un jour (compteur remis à zéro), qui partent ; pas celui au compteur épuisé, relancé il y a moins d'une heure, annulé, ou de plus de 5 jours ; sans les paramètres, elle est éteinte ({etats7})");

        // ================================================================ SED-008 CA08 : la file du greffe.
        var q1 = await LigneAsync(b, eF2, "file1@etude.example", maintenant.AddMinutes(-10));
        var q2 = await LigneAsync(b, eF2, "file2@etude.example", maintenant.AddMinutes(-1));
        var q3 = await LigneAsync(b, eNonProduite, "file3@etude.example", maintenant.AddMinutes(-10));
        var q4 = await LigneAsync(b, eF2, "file4@etude.example", maintenant.AddMinutes(-10), annulee: maintenant.AddMinutes(-5));
        var q5 = await LigneAsync(b, eF2, "file5@etude.example", maintenant.AddMinutes(-10), envoyee: maintenant.AddMinutes(-8));
        var q6 = await LigneAsync(b, eF2, "file6@etude.example", maintenant.AddDays(-30), erreur: "Envoie Mail : ancienne");
        var avantFile = Depots(depot);
        var dejaParti = await Ligne(b, q5, "DMEEE_DATE_ENVOI");
        var (stFile, file) = await Passer(http);
        var nouveaux = Depots(depot).Except(avantFile).ToArray();
        var etats8 = string.Join(",", await Task.WhenAll(new[] { q1, q2, q3, q4, q5, q6 }.Select(async l => await Ligne(b, l, "DMEEE_DATE_ENVOI") != "" ? "parti" : "reste")));
        exiger(stFile == HttpStatusCode.OK && file is { Groupes: 1, Envoyes: 1, Erreurs: 0, Relances: 0 } && nouveaux.Length == 1
               && LireCourriel(nouveaux[0]).Entete("To").Contains("file1@etude.example", StringComparison.Ordinal)
               && etats8 == "parti,reste,reste,reste,parti,reste" && await Ligne(b, q5, "DMEEE_DATE_ENVOI") == dejaParti,
            $"SED-008 CA08 : la file n'envoie que le courriel jamais parti, sans erreur, non annulé, préparé depuis plus de 5 minutes, dont le document est produit (P ou E) ; pas le trop récent, celui d'une édition non produite, l'annulé, le déjà parti (pas renvoyé), l'ancien en erreur ({etats8} ; {file?.Groupes} groupe(s))");

        // ================================================================ SED-008 CA09 : un courriel par groupe, ses documents reunis.
        var g1 = await LigneAsync(b, eG1, "groupe@etude.example", maintenant.AddMinutes(-10), sujet: "Vos pièces");
        var g2 = await LigneAsync(b, eG2, "groupe@etude.example", maintenant.AddMinutes(-10), sujet: "Vos pièces");
        var g3 = await LigneAsync(b, eG1, "groupe@etude.example", maintenant.AddMinutes(-10), sujet: "Vos pièces");
        var g4 = await LigneAsync(b, eG2, "groupe@etude.example", maintenant.AddMinutes(-10), sujet: "Une autre pièce");
        var avantGroupe = Depots(depot);
        var (stGroupe, groupe) = await Passer(http);
        var courrielsGroupe = Depots(depot).Except(avantGroupe).Select(LireCourriel).ToArray();
        var courrielPieces = courrielsGroupe.FirstOrDefault(c => c.Entete("Subject") == "Vos pièces");
        var textesPieces = courrielPieces?.Liens.Where(l => l.StartsWith("file:", StringComparison.OrdinalIgnoreCase)).Select(l => TextePdf(new Uri(l).LocalPath)).ToArray() ?? [];
        var liensGroupe = await Valeur(b.Greffe.Connexion, $"""
            SELECT CONCAT(COUNT(*), '|', COUNT(DISTINCT IdCourriel), '|', COUNT(DISTINCT Lien)) FROM sed.CourrielDocument WHERE IdLigneCourriel IN ({g1}, {g2}, {g3})
            """);
        exiger(stGroupe == HttpStatusCode.OK && groupe is { Groupes: 2, Envoyes: 4 } && courrielsGroupe.Length == 2 && courrielPieces is not null
               && textesPieces.Length == 2 && textesPieces.Any(t => t.Contains("PIECEDOCUMENTG1GREFFE", StringComparison.Ordinal))
               && textesPieces.Any(t => t.Contains("PIECEDOCUMENTG2GREFFE", StringComparison.Ordinal))
               && await Ligne(b, g1, "DMEEE_DATE_ENVOI") != "" && await Ligne(b, g2, "DMEEE_DATE_ENVOI") != "" && await Ligne(b, g3, "DMEEE_DATE_ENVOI") != ""
               && await Ligne(b, g4, "DMEEE_DATE_ENVOI") != "" && liensGroupe == "3|1|2",
            $"SED-008 CA09 : trois courriels aux mêmes destinataires, objet et texte partent en UN seul, leurs deux documents réunis (le même document une fois) ; un objet différent part à part ; chaque ligne est datée ({courrielsGroupe.Length} courriel(s) ; liens {liensGroupe})");

        // ================================================================ SED-008 CA10 : annuler un envoi.
        var f1 = await LigneAsync(b, eF, "annule@etude.example", maintenant.AddMinutes(-10), sujet: "Annulable", erreur: "Envoie Mail : panne");
        var f2 = await LigneAsync(b, eF2, "annule@etude.example", maintenant.AddMinutes(-10), sujet: "Annulable", erreur: "Envoie Mail : panne");
        var etat10 = await EtatAsync(b);
        var mAucun = await Refus(http, RoutesEnvoiDocuments.Annuler, new EnvoiParCourriel(eSansModele));
        var mParti = await Refus(http, RoutesEnvoiDocuments.Annuler, new EnvoiParCourriel(eA));
        var etat10b = await EtatAsync(b);
        var (stAnnuler, rAnnuler) = await Poster(http, RoutesEnvoiDocuments.Annuler, new EnvoiParCourriel(eF));
        var mDeja = await Refus(http, RoutesEnvoiDocuments.Annuler, new EnvoiParCourriel(eF));
        var mRelancerAnnule = await Refus(http, RoutesEnvoiDocuments.Relancer, new EnvoiParCourriel(eF));
        // Le lendemain, la relance automatique et la file : l'annule ne repart pas, l'autre (meme message, non annule) si.
        await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION_EMAIL SET DMEEE_DATE_CREATION = @c WHERE DMEEE_ID_DMEEE IN (@a, @b)",
                       ("@c", maintenant.AddDays(-1)), ("@a", f1), ("@b", f2));
        var (_, apresAnnulation) = await Passer(http);
        exiger(mAucun == "Aucun courriel n'est rattaché à cette édition." && mParti == "Ce courriel est déjà parti : son envoi ne peut plus être annulé."
               && etat10b == etat10 && stAnnuler == HttpStatusCode.OK && rAnnuler is { Fait: true, Avertissement: true }
               && rAnnuler.Message == MessagesEnvoiDocuments.Annule("Pièce F") + " " + MessagesEnvoiDocuments.MemeMessage(1)
               && await Ligne(b, f1, "DMEEE_DATE_ANNULATION") != "" && await Ligne(b, f1, "DMEEE_AUTEUR_ANNULATION") == Agent
               && mDeja == "L'envoi de ce courriel a déjà été annulé." && mRelancerAnnule == MessagesEnvoiDocuments.AnnuleNonRelancable
               && await Ligne(b, f1, "DMEEE_DATE_ENVOI") == "" && await Ligne(b, f2, "DMEEE_DATE_ENVOI") != "" && apresAnnulation is { Relances: 1 }
               && (await Valeur(b.Greffe.Connexion, $"SELECT TOP (1) CONCAT(Verbe, '|', IdObjet) FROM soc.Journal WHERE IdObjet = '{eF}' ORDER BY Id DESC")) == $"a desactive|{eF}",
            $"SED-008 CA10 : « Annuler l'envoi » d'un courriel non parti (ici en erreur) : daté et signé de l'agent, au journal, l'autre édition du même courriel est signalée ; refusé sans courriel, parti ou déjà annulé (au mot près de RIG v2) ; un envoi annulé ne se relance plus, ni par l'agent ni par la relance automatique, ni par la file ({rAnnuler?.Message})");

        // ================================================================ SED-008 CA11 (pont) : un geste de l'ecran part au serveur et se relit.
        var parPont = await EcranDocumentsProduits.AgirAsync(pont, Greffe, new GesteDocumentVue(EcranDocumentsProduits.EnvoyerCourriel, eH));
        var refusPont = await EcranDocumentsProduits.AgirAsync(pont, Greffe, new GesteDocumentVue(EcranDocumentsProduits.AnnulerCourriel, eH));
        var relue = (await EcranDocumentsProduits.LireAsync(pont, Greffe, null)).Documents.FirstOrDefault(d => d.IdEdition == eH)?.Courriel;
        exiger(parPont is { Fait: true } && parPont.Message.Contains("est parti à pont@etude.example", StringComparison.Ordinal)
               && refusPont is { Fait: false } && refusPont.Message == MessagesEnvoiDocuments.DejaParti
               && relue is { Etat: EtatsCourrielDocument.Envoye } && relue.Libelle.EndsWith("à pont@etude.example", StringComparison.Ordinal),
            $"SED-008 CA11 : par le pont de l'écran, « Envoyer par courriel » part au serveur et le document se relit « Envoyé » ; « Annuler l'envoi » d'un courriel parti rend le refus du serveur tel quel ({parPont.Message} | {refusPont.Message})");
    }
}
