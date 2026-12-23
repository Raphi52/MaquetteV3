using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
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
using RigV3.Serveur.Socle.Impression;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;
using static EditionsMoteurCheck.MaquetteBanc;

// ============================================================ LE BANC DE L'IMPRESSION (lot 13 du plan-78e3a1ea, 21/12/2026)
// SED-004 (accumuler des documents dans une file et l'imprimer en une fois), SED-005 (regrouper les impressions par lot, suivre un lot et le
// relancer), SED-006 (declarer les imprimantes du greffe et les noms que les documents utilisent) et SED-007 (liberer ses impressions en attente
// sur l'imprimante partagee du greffe), R\carnet\socle-editions.json. Un controle par critere, qui cite son id ; la numerotation des criteres est
// celle du compte rendu du lot (le carnet n'est pas sur ce poste) : a recaler sur le carnet (docs/reconstruction/editions-impression.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si l'impression etait fausse :
//   - une file de TROIS documents jamais produits, dont un en DEUX exemplaires, et un quatrieme marque « Ne pas imprimer » : l'envoi unique doit
//     porter, DANS L'ORDRE, UN, DEUX, DEUX, TROIS -- un document oublie, double, deplace ou non produit par le moteur commun se lit dans le PDF
//     (CONTRE-EPREUVE du lot : les exemplaires ignores a l'assemblage rendent SED-004 CA03 rouge) ;
//   - une file dont l'imprimante n'est pas declaree : elle doit passer en erreur, et sortir une fois l'imprimante declaree et le lot relance ;
//   - deux impressions retenues sur l'imprimante partagee : n'en liberer qu'une doit laisser l'autre ecartee (CONTRE-EPREUVE : la selection non
//     ecrite rend SED-007 CA03 rouge) ; l'impression d'un autre agent ne se libere pas ;
//   - l'agent sans les fonctions de RIG v2 : lirait ou ecrirait sans droit.
// L'imprimante physique est SIMULEE (ImprimanteFichier) : chaque envoi est un PDF ecrit dans un dossier jetable, relu ici par PdfPig.
// La vraie (ImprimanteWindows, lot 8 du plan-9ec7f16d) est jouee a la fin par VraieImprimante.cs, sur « Microsoft Print to PDF » SEULEMENT.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 950 000 et plus.
var echecs = new List<string>();
var reussis = 0;
void Exiger(bool ok, string quoi)
{
    if (ok) { reussis++; Console.WriteLine("  ok     " + quoi); }
    else { echecs.Add(quoi); Console.WriteLine("  ECHEC  " + quoi); }
}

if (args.Contains("--imprimante")) return await VraieImprimante.SeuleAsync(Exiger) && echecs.Count == 0 ? 0 : 1;
try { await Banc.JouerAsync(Exiger); }
catch (Exception e)
{
    echecs.Add("exception : " + e);
    Console.WriteLine(e);
}
Console.WriteLine();
Console.WriteLine($"EditionsImpressionCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static partial class Banc
{
    private const string Greffe = "9383", Agent = "banc.impression", Lecteur = "banc.lecteur", Autre = "autre.agent";
    private const int Demande = 3950501;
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

    private static async Task<byte[]?> Octets(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync() as byte[];
    }

    private static byte[] Zip(string nom, byte[] contenu)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var e = z.CreateEntry(nom).Open()) e.Write(contenu);
        return m.ToArray();
    }

    private static string RacineDepot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    /// <summary>Les deux bases, le greffe au catalogue, ses agents (les quatre fonctions de RIG v2, ou aucune) et les tables V2 de l'impression,
    /// aux types de RIG_DEV (ceux des jeux PROC_EDT_DIFF.sql et PROC_IMP_WIN.sql).</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdImpressionCommune");
        var greffe = await BaseJetable.CreerAsync("EdImpressionGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EDI', N'Éditions');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_IMPRESSION', 'Banc de l''impression'), ('BANC_LECTURE', 'Banc : sans les fonctions');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Impression', 'BIMP'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = @a THEN 'BANC_IMPRESSION' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
            SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('EDT_DIFF', 'Éditions différées'), ('RELANCELOT', 'Relancer un lot'),
                ('IMP_WIN', 'Imprimantes du greffe'), ('PROC_PAPERCUT', 'File d''impression')) v (Code, Libelle)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_IMPRESSION', 'EDT_DIFF'), ('BANC_IMPRESSION', 'RELANCELOT'),
                ('BANC_IMPRESSION', 'IMP_WIN'), ('BANC_IMPRESSION', 'PROC_PAPERCUT');
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc de l'impression"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await Executer(greffe.Connexion, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3950001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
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
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3950401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(40) NULL, DMNED_NUM_ORDRE_GROUPE int NULL,
                DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_ID_INFDS int NULL, DMNED_DATE_CREATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_ENVOI_AU_COFFRE bit NULL, DMNED_ENVOI_PAR_MAIL bit NULL);
            CREATE TABLE v2.LOT (LOT_NOM varchar(255) NOT NULL PRIMARY KEY, LOT_NUM_ORDRE tinyint NULL, LOT_ACTIF bit NULL,
                LOT_IMPRESSION_AUTO bit NULL, LOT_HEURE_IMPRESSION_AUTO datetime NULL, LOT_NOM_IMPRIMANTE varchar(255) NULL, LOT_DIRECT bit NULL,
                LOT_PERIODE_AFFICHAGE tinyint NULL DEFAULT 0, LOT_CODE_PARAMETRE_EDITION varchar(20) NULL, LOT_TAILLE_POSTSCRIPT int NULL,
                LOT_TRI_AUTO bit NULL, LOT_VISIBLE_EDTDIFF bit NOT NULL DEFAULT 1, LOT_IS_IMPRESSION_SUPPLEMENTAIRE_ACTIVE bit NOT NULL DEFAULT 0,
                LOT_IMPRIMANTE_SUPPLEMENTAIRE varchar(255) NULL);
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(40) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL,
                GPIMP_DATE_DEBUT datetime NULL, GPIMP_DATE_FIN datetime NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL, GPIMP_NB_TENTATIVES tinyint NULL,
                GPIMP_PHASE_TRAITEMENT varchar(10) NOT NULL);
            CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL,
                IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
            CREATE TABLE v2.TAG_POSTSCRIPT (TAGPS_NOM_TAG varchar(255) NOT NULL, TAGPS_NOM_IMPRIMANTE varchar(255) NOT NULL,
                TAGPS_CHAINE_POSTSCRIPT varchar(max) NULL, TAGPS_BAC_MANUEL bit NOT NULL DEFAULT 0, PRIMARY KEY (TAGPS_NOM_TAG, TAGPS_NOM_IMPRIMANTE));
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du banc|Palais du banc', 'GREFFE DU BANC', 'GREFFE DU BANC', 'Palais du banc - 38000 GRENOBLE',
                '04.00.00.00.00', '04.00.00.00.01', 'Palais du banc');
            INSERT INTO v2.CODE_GREFFE VALUES ('9383', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            INSERT INTO v2.DEMANDE VALUES (3950501, 'D2635500001', 'EDIT_BANC', NULL, '2021B09501', 'banc.impression');
            -- Les lots : un direct, quatre files differees (dont une sans imprimante et une d'Amitel), un inactif.
            INSERT INTO v2.LOT (LOT_NOM, LOT_NUM_ORDRE, LOT_ACTIF, LOT_NOM_IMPRIMANTE, LOT_DIRECT, LOT_VISIBLE_EDTDIFF) VALUES
                ('DIRECT_BANC', 1, 1, NULL, 1, 1), ('FILE_BANC', 2, 1, 'IMP_ACCUEIL', 0, 1), ('FILE_ERREUR', 3, 1, 'IMP_FANTOME', 0, 1),
                ('FILE_SANS', 4, 1, NULL, 0, 1), ('AMI_BANC', 5, 1, 'IMP_AMITEL', 0, 1), ('FILE_INACTIF', 6, 0, NULL, 0, 1);
            -- L'imprimante d'Amitel, deja declaree (reservee).
            INSERT INTO v2.IMPRIMANTE_EDITION VALUES ('IMP_AMITEL', 'AMITEL-MSP', 1);
            INSERT INTO v2.TAG_POSTSCRIPT (TAGPS_NOM_TAG, TAGPS_NOM_IMPRIMANTE, TAGPS_CHAINE_POSTSCRIPT, TAGPS_BAC_MANUEL) VALUES ('BAC_NORMAL', 'IMP_AMITEL', '', 0);
            -- L'impression retenue d'un autre agent : elle ne se libere pas par l'agent du banc.
            INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_CODE_GREFFE)
            VALUES ('ACCUEIL-ETAGE', SYSDATETIME(), 'ImpressionReussie', 1, '9201');
            INSERT INTO commun.PAPERCUT (PPC_ID_TRVIMPR, PPC_NUM_ORDRE, PPC_DATE_CREATION, PPC_UTILISATEUR, PPC_NOM_IMPRIMANTE, PPC_TITRE_LOT, PPC_TITRE,
                PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_NE_PAS_IMPRIMER, PPC_FICHIER)
            VALUES (SCOPE_IDENTITY(), 1, SYSDATETIME(), 'autre.agent', 'ACCUEIL-ETAGE', 'Courriers', 'Convocation d''un autre', 1, 1, 0, 0x255044462D);
            """);
        return new Bases(commune, greffe);
    }

    private static async Task<WebApplication> ServeurAsync(Bases b, string dossier, string? mode = null)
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
            s.Configuration[ImprimanteFichier.CleDossier] = dossier;
            if (mode is not null) s.Configuration[ImprimanteWindows.CleMode] = mode;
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

    /// <summary>Un fichier range dans GED_RIG comme RIG v2 (une archive ZIP) ; rend son numero.</summary>
    private static async Task<string> RangerAsync(Bases b, byte[] contenu, string extension, string reference)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, @x, @f, @nom, @r, 'banc', SYSDATETIME())
            """, ("@n", numero), ("@x", extension), ("@f", Zip($"{numero}.{extension}", contenu)), ("@nom", $"{numero}.{extension}"), ("@r", reference));
        return numero;
    }

    /// <summary>Le flux d'une piece : la maquette du banc y lit « Nom Affaire ».</summary>
    private static string Flux(string valeur) => $"""
        <?xml version="1.0" encoding="ISO-8859-1"?>
        <DOCUMENT LIBELLE="BANC"><ETAPE LIBELLE="Affichage PC"><OPERATION LIBELLE="Infos PC"><ULT LIBELLE="Nom Affaire" VALEUR="{valeur}"/></OPERATION></ETAPE></DOCUMENT>
        """;

    /// <summary>Une edition a produire (phase C, jamais produite), son flux deja dans la GED ; rend son id.</summary>
    private static async Task<int> EditionAsync(Bases b, string libelle, string contenu, string phase = "C", int exemplaires = 1, bool impression = false,
                                                string? groupe = null, string? document = null)
    {
        var flux = await RangerAsync(b, Encoding.Latin1.GetBytes(Flux(contenu)), "xml", "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX");
        return int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_MAQUETTE, DMNED_TYPE_GENERATION,
                DMNED_NUM_DOCUMENT_EDITION, DMNED_NUM_DOCUMENT_FLUX, DMNED_DESIGNATION_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_IMPRESSION,
                DMNED_AFF_AVANT_IMPRESSION, DMNED_CODE_PROCESSUS, DMNED_TYPE_PAPIER, DMNED_NOMBRE_EXEMPLAIRE, DMNED_NUM_GROUPE, DMNED_DATE_CREATION,
                DMNED_UTILISATEUR, DMNED_ENVOI_AU_COFFRE, DMNED_ENVOI_PAR_MAIL)
            OUTPUT INSERTED.DMNED_ID_DMNED
            VALUES (@d, @p, @l, 'BANC_PIECE', 'FUSION_RIG', @doc, @f, 'Maître Jean MANDATAIRE', '1 rue du Banc|38000 GRENOBLE', @i, 0, 'EDIT_BANC', 'NORMAL', @x,
                @g, SYSDATETIME(), @u, 0, 0)
            """, ("@d", Demande), ("@p", phase), ("@l", libelle), ("@doc", document), ("@f", flux), ("@i", impression), ("@x", exemplaires), ("@g", groupe),
            ("@u", Agent)), CultureInfo.InvariantCulture);
    }

    private static Task<string> ColonneAsync(Bases b, int id, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT ISNULL(CONVERT(varchar(255), {colonne}), '') FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ("@id", id));

    private static Task<string> GroupeAsync(Bases b, string groupe, string colonne)
        => Valeur(b.Greffe.Connexion, $"SELECT ISNULL(CONVERT(varchar(255), {colonne}, 126), '') FROM v2.GROUPE_IMPRESSION WHERE GPIMP_NUM_GROUPE = @g", ("@g", groupe));

    /// <summary>Ce qu'un geste change : editions (groupe, phase, document), groupes, imprimantes, etiquettes, retenues, travaux, journal.</summary>
    private static Task<string> EtatAsync(Bases b) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT((SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, ':', DMNED_PHASE_TRAITEMENT, ':', DMNED_NUM_GROUPE, ':', DMNED_LOT, ':', DMNED_IMPRESSION, ':',
                                                DMNED_NUM_DOCUMENT_EDITION), ',') WITHIN GROUP (ORDER BY DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION), ' / ',
                      (SELECT STRING_AGG(CONCAT(GPIMP_NUM_GROUPE, ':', GPIMP_PHASE_TRAITEMENT, ':', GPIMP_NOM_IMPRIMANTE, ':', CONVERT(varchar(30), GPIMP_DATE_FIN, 126)), ',')
                       WITHIN GROUP (ORDER BY GPIMP_NUM_GROUPE) FROM v2.GROUPE_IMPRESSION), ' / ',
                      (SELECT STRING_AGG(CONCAT(IMPED_NOM_LOGIQUE, ':', IMPED_NOM_PHYSIQUE), ',') WITHIN GROUP (ORDER BY IMPED_NOM_LOGIQUE) FROM v2.IMPRIMANTE_EDITION), ' / ',
                      (SELECT COUNT(*) FROM v2.TAG_POSTSCRIPT), ' / ',
                      (SELECT STRING_AGG(CONCAT(PPC_ID_PPC, ':', PPC_NE_PAS_IMPRIMER, ':', CONVERT(varchar(30), PPC_DATE_IMPRESSION, 126)), ',') WITHIN GROUP (ORDER BY PPC_ID_PPC)
                       FROM commun.PAPERCUT), ' / ',
                      (SELECT COUNT(*) FROM commun.TRAVAIL_IMPRESSION), ' / ', (SELECT COUNT(*) FROM soc.Journal), ' / ', (SELECT COUNT(*) FROM v2.GED_RIG))
        """);

    private static Task<string> DernierJournalAsync(Bases b) => Valeur(b.Greffe.Connexion,
        "SELECT TOP (1) CONCAT(Verbe, '|', Ecran, '|', IdObjet, '|', Famille) FROM soc.Journal ORDER BY Id DESC");

    private static async Task<(HttpStatusCode Statut, ResultatGeste? R)> Poster<T>(HttpClient http, string route, T corps)
    {
        var reponse = await http.PostAsJsonAsync(RoutesImpression.Pour(route, Greffe), corps, Json);
        var texte = await reponse.Content.ReadAsStringAsync();
        ResultatGeste? r = null;
        try { r = JsonSerializer.Deserialize<ResultatGeste>(texte, Json); } catch (JsonException) { }
        return (reponse.StatusCode, r);
    }

    private static async Task<(HttpStatusCode Statut, T? Lu)> Lire<T>(HttpClient http, string route) where T : class
    {
        var reponse = await http.GetAsync(RoutesImpression.Pour(route, Greffe));
        return (reponse.StatusCode, reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<T>(Json) : null);
    }

    /// <summary>Le message d'un refus (422) ; « (pas un refus : ...) » sinon.</summary>
    private static async Task<string> Refus<T>(HttpClient http, string route, T corps)
        => await Poster(http, route, corps) is (HttpStatusCode.UnprocessableEntity, { } r) ? r.Message : "(pas un refus)";

    /// <summary>Le texte de chaque page d'un PDF : ses lettres dans l'ordre du flux, sans blancs (comme le banc du lot 12).</summary>
    private static string[] Pages(byte[]? pdf)
    {
        if (pdf is null) return [];
        using var l = PdfDocument.Open(pdf);
        return [.. l.GetPages().Select(p => string.Concat(p.Letters.Select(x => x.Value)).Replace(" ", "", StringComparison.Ordinal))];
    }

    /// <summary>Le mot de chaque page (UN, DEUX...), lu apres « PIECE DOCUMENT ».</summary>
    private static string Mots(byte[]? pdf)
        => string.Join(",", Pages(pdf).Select(t => t.Contains("DOCUMENT", StringComparison.Ordinal) ? t[(t.IndexOf("DOCUMENT", StringComparison.Ordinal) + 8)..].Split('G')[0] : "?"));

    /// <summary>Les envois de l'imprimante simulee <paramref name="physique"/>, du plus ancien au plus recent.</summary>
    private static string[] Envois(string dossier, string physique)
    {
        var d = Path.Combine(dossier, physique);
        return Directory.Exists(d) ? [.. Directory.GetFiles(d, "*.pdf").Order(StringComparer.Ordinal)] : [];
    }

    // ================================================================ LE BANC
    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        await using var b = await PreparerAsync(RacineDepot());
        var dossier = Path.Combine(Path.GetTempPath(), "EdImpressionBanc-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dossier);
        try
        {
            await JouerAsync(b, dossier, exiger);
            await ImprimerPourDeVraiAsync(b, dossier, exiger);
        }
        finally { if (Directory.Exists(dossier)) Directory.Delete(dossier, recursive: true); }
    }

    private static async Task JouerAsync(Bases b, string dossier, Action<bool, string> exiger)
    {
        // La maquette : une page par piece, « PIECE » puis le nom lu dans le flux ; un pied qui ne recopie rien.
        var docx = Docx(P(T("PIECE ") + Champ("TableStart:Affichage_PC") + Champ("TableStart:Infos_PC") + Champ("AffichagePC-InfosPC-NomAffaire")
                          + Champ("TableEnd:Infos_PC") + Champ("TableEnd:Affichage_PC") + T(" GREFFE")),
                        P(T("IMPRESSION ENTETE")), P(T("IMPRESSION ENTETE")), P(T("Page ") + Page("PAGE")));
        var numeroDocx = await RangerAsync(b, docx, "docx", "MAQUETTE.MQTT_NUM_DOCUMENT_DOCX");
        await Executer(b.Greffe.Connexion, "INSERT INTO v2.MAQUETTE VALUES ('BANC_PIECE', 'Banc : une pièce', @n)", ("@n", numeroDocx));

        await using var app = await ServeurAsync(b, dossier);
        using var http = Client(app, Agent);
        using var lecteur = Client(app, Lecteur);
        var pont = Pont(app, Agent);

        // ================================================================ SED-006 : les imprimantes du greffe et les noms des documents.
        var etat0 = await EtatAsync(b);
        var (impSansDroit, _) = await Lire<ImprimantesDuGreffe>(lecteur, RoutesImpression.Imprimantes);
        var (declSansDroit, _) = await Poster(lecteur, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", "ACCUEIL-RDC"));
        var (supSansDroit, _) = await Poster(lecteur, RoutesImpression.SupprimerImprimante, new NomImprimante("IMP_AMITEL"));
        exiger(impSansDroit == HttpStatusCode.Forbidden && declSansDroit == HttpStatusCode.Forbidden && supSansDroit == HttpStatusCode.Forbidden
               && await EtatAsync(b) == etat0,
            $"SED-006 CA05 : sans la fonction IMP_WIN, la liste des imprimantes, la déclaration et la suppression rendent 403, rien n'est écrit ({(int)impSansDroit}, {(int)declSansDroit}, {(int)supSansDroit})");

        var (stImp, imp0) = await Lire<ImprimantesDuGreffe>(http, RoutesImpression.Imprimantes);
        exiger(stImp == HttpStatusCode.OK && imp0 is { Imprimantes: [{ Nom: "IMP_AMITEL", Physique: "AMITEL-MSP", ReserveeAmitel: true, TypesPapier: ["NORMAL"] }] }
               && string.Join(",", imp0.ADeclarer.Select(n => $"{n.Nom}:{n.Lots}")) == "IMP_ACCUEIL:1,IMP_FANTOME:1",
            $"SED-006 CA01 : les imprimantes déclarées (nom, imprimante physique, types de papier, réservée à Amitel) et les noms que les lots utilisent sans déclaration ({string.Join(",", imp0?.ADeclarer.Select(n => n.Nom) ?? [])})");

        var etat1 = await EtatAsync(b);
        var mVide = await Refus(http, RoutesImpression.Imprimantes, new RedirectionImprimante(" ", "ACCUEIL-RDC"));
        var mPhysique = await Refus(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", ""));
        var mLong = await Refus(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", new string('X', 256)));
        var mDoublon = await Refus(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", "ACCUEIL-RDC", "normal, NORMAL"));
        exiger(mVide == "« Nom » est obligatoire." && mPhysique == "« Redirigée vers l'imprimante physique » est obligatoire." && mLong.Contains("255 caractères")
               && mDoublon == "Le type de papier 'NORMAL' existe déjà." && await EtatAsync(b) == etat1,
            $"SED-006 CA02 : déclarer sans nom, sans imprimante physique, trop long ou avec un type de papier en double est refusé au mot près de RIG v2, rien n'est écrit ({mVide} | {mPhysique} | {mDoublon})");
        var (stDecl, decl) = await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", "ACCUEIL-RDC"));
        var tags = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(TAGPS_NOM_TAG, ',') WITHIN GROUP (ORDER BY TAGPS_NOM_TAG) FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = 'IMP_ACCUEIL'");
        var (_, imp1) = await Lire<ImprimantesDuGreffe>(http, RoutesImpression.Imprimantes);
        exiger(stDecl == HttpStatusCode.OK && decl is { Fait: true } && tags == "BAC_LRAR,BAC_NORMAL,BAC_SECURISE"
               && await DernierJournalAsync(b) == $"a cree|{MessagesImpression.Ecran}|IMP_ACCUEIL|reglage"
               && imp1 is not null && imp1.ADeclarer.All(n => n.Nom != "IMP_ACCUEIL")
               && imp1.Imprimantes.Any(i => i is { Nom: "IMP_ACCUEIL", Physique: "ACCUEIL-RDC", Appels: 1, TypesPapier: ["LRAR", "NORMAL", "SECURISE"] }),
            $"SED-006 CA02 : le nom que le lot utilise est déclaré, redirigé vers ACCUEIL-RDC, avec les trois types de papier de RIG v2 ; au journal ; il n'est plus à déclarer ({decl?.Message} ; {tags})");

        var (stModif, modif) = await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("imp_accueil", "ACCUEIL-ETAGE", "normal, a3"));
        var tags2 = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(TAGPS_NOM_TAG, ',') WITHIN GROUP (ORDER BY TAGPS_NOM_TAG) FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = 'IMP_ACCUEIL'");
        var physiqueApres = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(CONCAT(IMPED_NOM_LOGIQUE, '=', IMPED_NOM_PHYSIQUE), ',') FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE LIKE 'IMP_ACC%'");
        var etat2 = await EtatAsync(b);
        var mRien = await Refus(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_ACCUEIL", "ACCUEIL-ETAGE"));
        exiger(stModif == HttpStatusCode.OK && tags2 == "BAC_A3,BAC_NORMAL" && physiqueApres == "IMP_ACCUEIL=ACCUEIL-ETAGE"
               && await DernierJournalAsync(b) == $"a modifie|{MessagesImpression.Ecran}|IMP_ACCUEIL|reglage"
               && mRien.StartsWith("Rien à enregistrer", StringComparison.Ordinal) && await EtatAsync(b) == etat2,
            $"SED-006 CA03 : redéclarer le même nom (casse ignorée) change sa redirection et ses types de papier, le nom reste ; sans changement, refusé ({modif?.Message} ; {tags2} ; {mRien})");

        var mAppelee = await Refus(http, RoutesImpression.SupprimerImprimante, new NomImprimante("IMP_ACCUEIL"));
        var etat3 = await EtatAsync(b);
        await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_LIBRE", "LIBRE-1"));
        var (stSup, sup) = await Poster(http, RoutesImpression.SupprimerImprimante, new NomImprimante("imp_libre"));
        var libreReste = await Valeur(b.Greffe.Connexion, "SELECT CONCAT((SELECT COUNT(*) FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = 'IMP_LIBRE'), '/', (SELECT COUNT(*) FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = 'IMP_LIBRE'))");
        exiger(mAppelee.Contains("0 groupe(s) d'impression et 1 lot(s)") && etat3 == etat2 && stSup == HttpStatusCode.OK && libreReste == "0/0"
               && sup!.Message.Contains("3 étiquette(s)") && await DernierJournalAsync(b) == $"a supprime|{MessagesImpression.Ecran}|IMP_LIBRE|reglage",
            $"SED-006 CA04 : une imprimante qu'un lot appelle ne se supprime pas (rien n'est écrit) ; une imprimante que rien n'appelle est retirée avec ses étiquettes ({mAppelee} | {sup?.Message})");

        // ================================================================ SED-004 : accumuler dans une file, l'imprimer en une fois.
        var e1 = await EditionAsync(b, "Pièce un", "DOCUMENT UN");
        var e2 = await EditionAsync(b, "Pièce deux", "DOCUMENT DEUX", exemplaires: 2);
        var e3 = await EditionAsync(b, "Pièce trois", "DOCUMENT TROIS");
        var e4 = await EditionAsync(b, "Pièce barrée", "DOCUMENT QUATRE");
        var e5 = await EditionAsync(b, "Pièce émise", "DOCUMENT CINQ", phase: "E");
        var ePt = await EditionAsync(b, "Pièce en cours", "DOCUMENT PT", phase: "PT");

        var etat4 = await EtatAsync(b);
        var (filesSansDroit, _) = await Lire<FilesImpression>(lecteur, RoutesImpression.Files);
        var (mettreSansDroit, _) = await Poster(lecteur, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e1]));
        var (imprimerSansDroit, _) = await Poster(lecteur, RoutesImpression.ImprimerFile, new ImpressionFile("X", null));
        exiger(filesSansDroit == HttpStatusCode.Forbidden && mettreSansDroit == HttpStatusCode.Forbidden && imprimerSansDroit == HttpStatusCode.Forbidden
               && await EtatAsync(b) == etat4,
            $"SED-004 CA05 : sans la fonction EDT_DIFF, les files, la mise en file et l'impression rendent 403, rien n'est écrit ({(int)filesSansDroit}, {(int)mettreSansDroit}, {(int)imprimerSansDroit})");

        var mDirect = await Refus(http, RoutesImpression.MettreEnFile, new MiseEnFile("DIRECT_BANC", [e1]));
        var mInconnu = await Refus(http, RoutesImpression.MettreEnFile, new MiseEnFile("LOT_INCONNU", [e1]));
        var mInactif = await Refus(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_INACTIF", [e1]));
        var (stEmise, rEmise) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e1, e5]));
        var mEnCours = await Refus(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [ePt]));
        exiger(mDirect.Contains("imprime en direct") && mInconnu.Contains("n'existe pas") && mInactif.Contains("n'est pas actif")
               && stEmise == HttpStatusCode.UnprocessableEntity && rEmise!.Erreurs.Length == 1 && rEmise.Erreurs[0].Id == e5.ToString(CultureInfo.InvariantCulture)
               && rEmise.Message.Contains("émise") && mEnCours.Contains("en cours de traitement") && await EtatAsync(b) == etat4,
            $"SED-004 CA02 : une file directe, inconnue ou inactive, une édition émise ou en cours n'entrent pas ; une seule refusée et rien n'est écrit, pas même la bonne ({mDirect} | {rEmise?.Message} | {mEnCours})");

        var (stMettre, mettre) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e1, e2, e3]));
        var groupe = mettre?.Ids?.FirstOrDefault() ?? "";
        var groupesApres1 = await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION");
        var (stMettre2, _) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("file_banc", [e4]));
        var groupesApres2 = await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION");
        var mDeja = await Refus(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e1]));
        var dansGroupe = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(CONCAT(DMNED_ID_DMNED, ':', DMNED_LOT, ':', DMNED_IMPRESSION), ',') WITHIN GROUP (ORDER BY DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_GROUPE = @g", ("@g", groupe));
        exiger(stMettre == HttpStatusCode.OK && stMettre2 == HttpStatusCode.OK && groupesApres1 == "1" && groupesApres2 == "1"
               && await GroupeAsync(b, groupe, "GPIMP_PHASE_TRAITEMENT") == "I" && await GroupeAsync(b, groupe, "GPIMP_NOM_LOT") == "FILE_BANC"
               && await GroupeAsync(b, groupe, "GPIMP_NOM_IMPRIMANTE") == "IMP_ACCUEIL" && await GroupeAsync(b, groupe, "GPIMP_DATE_FIN") == ""
               && dansGroupe == $"{e1}:FILE_BANC:1,{e2}:FILE_BANC:1,{e3}:FILE_BANC:1,{e4}:FILE_BANC:1" && mDeja.Contains("déjà dans un groupe"),
            $"SED-004 CA02 : les documents s'accumulent dans la file ouverte du lot -- créée au premier (phase I, l'imprimante du lot), reprise ensuite -- ; un document déjà en file n'entre pas deux fois ({mettre?.Message} ; {dansGroupe})");

        var (stFiles, files) = await Lire<FilesImpression>(http, RoutesImpression.Files);
        var file = files?.Files.FirstOrDefault(f => f.Groupe == groupe);
        exiger(stFiles == HttpStatusCode.OK && file is { Lot: "FILE_BANC", Imprimante: "IMP_ACCUEIL", Documents: 4 }
               && string.Join(",", file.Detail.Select(d => d.IdEdition)) == $"{e1},{e2},{e3},{e4}" && file.Detail.All(d => !d.Produit && d.Imprimer)
               && files!.LotsDifferes.SequenceEqual(["AMI_BANC", "FILE_BANC", "FILE_ERREUR", "FILE_SANS"]) && files.Imprimantes.Contains("IMP_ACCUEIL"),
            $"SED-004 CA01 : la file ouverte, ses documents dans l'ordre du groupe, pas encore produits ; les files où accumuler (ni le lot direct ni l'inactif) et les imprimantes ({string.Join(",", files?.LotsDifferes ?? [])})");

        // « Ne pas imprimer » sur le quatrieme, comme dans « Éditions différées » (EcrivainEditionsDifferees) : il quitte la file a la cloture.
        await Executer(b.Greffe.Connexion, "UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0 WHERE DMNED_ID_DMNED = @id", ("@id", e4));

        // Les refus de l'impression : une file sans imprimante, une imprimante inconnue, la file d'Amitel.
        var e9 = await EditionAsync(b, "Pièce sans imprimante", "DOCUMENT NEUF");
        var e10 = await EditionAsync(b, "Pièce d'Amitel", "DOCUMENT DIX");
        var (_, rSans) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_SANS", [e9]));
        var (_, rAmi) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("AMI_BANC", [e10]));
        var groupeSans = rSans?.Ids?.FirstOrDefault() ?? "";
        var groupeAmi = rAmi?.Ids?.FirstOrDefault() ?? "";
        var etat5 = await EtatAsync(b);
        var mSansImprimante = await Refus(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupeSans, null));
        var mImprimanteInconnue = await Refus(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupe, "IMP_INCONNUE"));
        var mAmitel = await Refus(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupeAmi, null));
        exiger(mSansImprimante == "Vous devez choisir une imprimante pour pouvoir clôturer" && mImprimanteInconnue.Contains("n'est pas une imprimante d'édition du greffe")
               && mAmitel == MessagesImpression.FileAmitel && await EtatAsync(b) == etat5 && Directory.GetFiles(dossier, "*.pdf", SearchOption.AllDirectories).Length == 0,
            $"SED-004 CA04 : une file sans imprimante, une imprimante inconnue, la file d'Amitel par un agent du greffe : refusées au mot près de RIG v2, rien n'est écrit ni imprimé ({mSansImprimante} | {mAmitel})");

        // La file de TROIS documents, imprimee EN UNE FOIS sur l'imprimante simulee (CONTRE-EPREUVE du lot).
        var (stImprimer, imprimer) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupe, null));
        var envois = Envois(dossier, "ACCUEIL-ETAGE");
        var pdf = envois.Length == 1 ? await File.ReadAllBytesAsync(envois[0]) : null;
        var phases = string.Join(",", await Task.WhenAll(new[] { e1, e2, e3 }.Select(e => ColonneAsync(b, e, "DMNED_PHASE_TRAITEMENT"))));
        var produits = (await Task.WhenAll(new[] { e1, e2, e3 }.Select(e => ColonneAsync(b, e, "DMNED_NUM_DOCUMENT_EDITION")))).All(d => d.Length > 0);
        var travail = await Valeur(b.Greffe.Connexion, "SELECT TOP (1) CONCAT(TRVIMPR_STATUS, ':', TRVIMPR_NB_FICHIERS, ':', TRVIMPR_NB_PAGES, ':', TRVIMPR_NOM_IMPRIMANTE) FROM commun.TRAVAIL_IMPRESSION WHERE TRVIMPR_CODE_GREFFE = @g ORDER BY TRVIMPR_ID DESC", ("@g", Greffe));
        exiger(stImprimer == HttpStatusCode.OK && imprimer is { Fait: true, Avertissement: false } && Mots(pdf) == "UN,DEUX,DEUX,TROIS"
               && phases == "E,E,E" && produits && await ColonneAsync(b, e4, "DMNED_NUM_GROUPE") == ""
               && await GroupeAsync(b, groupe, "GPIMP_PHASE_TRAITEMENT") == "E" && await GroupeAsync(b, groupe, "GPIMP_DATE_FIN") != ""
               && travail == "ImpressionReussie:3:4:ACCUEIL-ETAGE",
            $"SED-004 CA03 : la file de trois documents est imprimée EN UNE FOIS -- un seul envoi sur l'imprimante physique d'IMP_ACCUEIL, dans l'ordre, le deuxième en deux exemplaires, chaque document produit par le moteur commun ; la barrée quitte la file ; file et documents émis, travail réussi ({imprimer?.Message} ; pages {Mots(pdf)} ; {travail})");
        var (_, filesApres) = await Lire<FilesImpression>(http, RoutesImpression.Files);
        var journalFile = await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM soc.Journal WHERE Ecran = @e AND IdObjet = @g", ("@e", MessagesImpression.Ecran), ("@g", groupe));
        exiger(filesApres is not null && filesApres.Files.All(f => f.Groupe != groupe) && int.Parse(journalFile, CultureInfo.InvariantCulture) >= 2,
            $"SED-004 CA03 : la file imprimée n'est plus ouverte ; sa clôture et son impression sont au journal des gestes ({journalFile} ligne(s))");

        // ================================================================ SED-005 : les lots, suivre, relancer.
        var etat6 = await EtatAsync(b);
        var (lotsSansDroit, _) = await Lire<LotsImpression>(lecteur, RoutesImpression.Lots);
        var (relanceSansDroit, _) = await Poster(lecteur, RoutesImpression.Relancer, new RelanceLot(groupe, true));
        exiger(lotsSansDroit == HttpStatusCode.Forbidden && relanceSansDroit == HttpStatusCode.Forbidden && await EtatAsync(b) == etat6,
            $"SED-005 CA05 : sans la fonction RELANCELOT, les lots et la relance rendent 403, rien n'est écrit ({(int)lotsSansDroit}, {(int)relanceSansDroit})");

        // Une file dont l'imprimante n'est pas declaree : l'impression echoue, le groupe passe en erreur.
        var e6 = await EditionAsync(b, "Pièce six", "DOCUMENT SIX");
        var (_, rErreur) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_ERREUR", [e6]));
        var groupeErreur = rErreur?.Ids?.FirstOrDefault() ?? "";
        var (stEchec, echec) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupeErreur, null));
        var travailEchec = await Valeur(b.Greffe.Connexion, "SELECT TOP (1) CONCAT(TRVIMPR_STATUS, '|', TRVIMPR_RAISON_ECHEC) FROM commun.TRAVAIL_IMPRESSION WHERE TRVIMPR_CODE_GREFFE = @g ORDER BY TRVIMPR_ID DESC", ("@g", Greffe));
        exiger(stEchec == HttpStatusCode.OK && echec is { Fait: true, Avertissement: true } && echec.Message.Contains("IMP_FANTOME")
               && await GroupeAsync(b, groupeErreur, "GPIMP_PHASE_TRAITEMENT") == "PZ" && await ColonneAsync(b, e6, "DMNED_PHASE_TRAITEMENT") == "C"
               && travailEchec.StartsWith("ImpressionEchouee|L'imprimante « IMP_FANTOME » n'est pas déclarée", StringComparison.Ordinal)
               && Envois(dossier, "IMP_FANTOME").Length == 0,
            $"SED-005 CA02 : une impression qui ne part pas laisse le groupe en erreur (PZ) avec son motif au travail d'impression ; rien n'est imprimé ({echec?.Message})");

        var (stLots, lots) = await Lire<LotsImpression>(http, RoutesImpression.Lots);
        var gEmis = lots?.Lots.FirstOrDefault(l => l.Nom == "FILE_BANC")?.Groupes.FirstOrDefault(g => g.Groupe == groupe);
        var gErreur = lots?.Lots.FirstOrDefault(l => l.Nom == "FILE_ERREUR")?.Groupes.FirstOrDefault(g => g.Groupe == groupeErreur);
        var travaux = lots?.Travaux ?? [];
        exiger(stLots == HttpStatusCode.OK && gEmis is { Etat: "Emis", Editions: 3, Imprimees: 3, Relancable: true, Imprimante: "IMP_ACCUEIL" }
               && gErreur is { Etat: "Erreur", Phase: "PZ", Relancable: true } && gErreur.Motif!.Contains("n'est pas déclarée") && lots!.Erreurs == 1
               && lots.Lots.First(l => l.Nom == "FILE_ERREUR").Erreurs == 1 && lots.Lots.Any(l => l is { Nom: "DIRECT_BANC", Direct: true })
               && travaux.Length == 2 && travaux[0].Statut == "ImpressionEchouee" && travaux[1].Sortie == envois.FirstOrDefault(),
            $"SED-005 CA01 : les lots du greffe et leurs groupes -- émis (3 éditions, 3 imprimées), en erreur avec son motif --, le nombre d'erreurs et les derniers travaux avec leur sortie ({gEmis?.Etat}, {gErreur?.Etat}, {lots?.Erreurs} erreur(s), {travaux.Length} travaux)");
        var vue = await EcranImpressions.LireAsync(pont, Greffe);
        exiger(vue is { Mode: EcranImpressions.Serveur, Lots.Mode: EcranImpressions.Serveur, Files.Mode: EcranImpressions.Serveur, Imprimantes.Mode: EcranImpressions.Serveur }
               && vue.Lots.Valeur!.Erreurs == 1 && vue.Attente.Valeur is { Actif: false },
            $"SED-005 CA01 : le pont de l'écran lit ses quatre parties sur le serveur ({vue.Mode} ; lots {vue.Lots.Mode}, files {vue.Files.Mode}, imprimantes {vue.Imprimantes.Mode}, en attente {vue.Attente.Mode})");

        // Les refus de la relance : une file encore ouverte (I), un groupe en cours d'emission (PT), un groupe inconnu, rien a relancer.
        await Executer(b.Greffe.Connexion, "INSERT INTO v2.GROUPE_IMPRESSION VALUES ('G-EN-COURS-BANC', 'FILE_BANC', SYSDATETIME(), NULL, 'IMP_ACCUEIL', NULL, 'PT')");
        var etat7 = await EtatAsync(b);
        var mInitial = await Refus(http, RoutesImpression.Relancer, new RelanceLot(groupeSans, false));
        var mPt = await Refus(http, RoutesImpression.Relancer, new RelanceLot("G-EN-COURS-BANC", true));
        var mGroupeInconnu = await Refus(http, RoutesImpression.Relancer, new RelanceLot("G-INCONNU", true));
        var mRienARelancer = await Refus(http, RoutesImpression.Relancer, new RelanceLot(groupe, false));
        exiger(mInitial.Contains("« Initial »") && mPt.Contains("« En cours d'émission »") && mGroupeInconnu.Contains("introuvable")
               && mRienARelancer.Contains("Tout réimprimer") && await EtatAsync(b) == etat7,
            $"SED-005 CA04 : une file ouverte, un groupe en cours d'émission, un groupe inconnu, un groupe sans document manquant ne se relancent pas « Imprimer » ; rien n'est écrit ({mInitial} | {mPt} | {mRienARelancer})");
        await Executer(b.Greffe.Connexion, "DELETE FROM v2.GROUPE_IMPRESSION WHERE GPIMP_NUM_GROUPE = 'G-EN-COURS-BANC'");

        // La relance : l'imprimante declaree (SED-006), le groupe en erreur relance par le PONT de l'ecran, puis « Tout réimprimer ».
        await Poster(http, RoutesImpression.Imprimantes, new RedirectionImprimante("IMP_FANTOME", "FANTOME-1"));
        var relance = await EcranImpressions.AgirAsync(pont, Greffe, new GesteImpressionsVue(EcranImpressions.Relancer, Groupe: groupeErreur));
        var envoisFantome = Envois(dossier, "FANTOME-1");
        var pdfFantome = envoisFantome.Length == 1 ? await File.ReadAllBytesAsync(envoisFantome[0]) : null;
        var (stTout, tout) = await Poster(http, RoutesImpression.Relancer, new RelanceLot(groupe, true));
        var envois2 = Envois(dossier, "ACCUEIL-ETAGE");
        var pdf2 = envois2.Length == 2 ? await File.ReadAllBytesAsync(envois2[1]) : null;
        exiger(relance is { Fait: true, Avertissement: false } && Mots(pdfFantome) == "SIX" && await GroupeAsync(b, groupeErreur, "GPIMP_PHASE_TRAITEMENT") == "E"
               && await ColonneAsync(b, e6, "DMNED_PHASE_TRAITEMENT") == "E" && await ColonneAsync(b, e6, "DMNED_NUM_DOCUMENT_EDITION") != ""
               && stTout == HttpStatusCode.OK && tout is { Fait: true, Avertissement: false } && Mots(pdf2) == "UN,DEUX,DEUX,TROIS"
               && await GroupeAsync(b, groupe, "GPIMP_PHASE_TRAITEMENT") == "E"
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM commun.TRAVAIL_IMPRESSION WHERE TRVIMPR_STATUS = 'ImpressionReussie' AND TRVIMPR_CODE_GREFFE = @g", ("@g", Greffe)) == "3",
            $"SED-005 CA03 : une fois l'imprimante déclarée, le groupe en erreur relancé par l'écran sort sur FANTOME-1 et passe émis ; « Tout réimprimer » renvoie toute la file émise, dans l'ordre ({relance.Message} | {tout?.Message})");

        // ================================================================ SED-007 : les impressions retenues sur l'imprimante partagee.
        var etat8 = await EtatAsync(b);
        var (attenteSansDroit, _) = await Lire<ImpressionsEnAttente>(lecteur, RoutesImpression.EnAttente);
        var (libererSansDroit, _) = await Poster(lecteur, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [1]));
        exiger(attenteSansDroit == HttpStatusCode.Forbidden && libererSansDroit == HttpStatusCode.Forbidden && await EtatAsync(b) == etat8,
            $"SED-007 CA05 : sans la fonction PROC_PAPERCUT, les impressions en attente et leur libération rendent 403, rien n'est écrit ({(int)attenteSansDroit}, {(int)libererSansDroit})");

        var (_, inactif) = await Lire<ImpressionsEnAttente>(http, RoutesImpression.EnAttente);
        var mInactifPc = await Refus(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [1]));
        exiger(inactif is { Actif: false, Motif: MessagesImpression.PaperCutInactif, Impressions: [] } && mInactifPc == MessagesImpression.PaperCutInactif && await EtatAsync(b) == etat8,
            $"SED-007 CA04 : sans PaperCut pour le greffe, « {MessagesImpression.PaperCutInactif} » : rien à libérer, rien n'est écrit");

        // PaperCut actif pour le greffe (reglage de la base commune, lot 5), et l'agent retient sur ACCUEIL-ETAGE (sa preference, par le pont).
        await Executer(b.Commune.Connexion, """
            INSERT INTO soc.GreffeInfoV2 (CodeGreffe, Colonne, Valeur, Texte, TypeV2, ReprisLe) VALUES (@g, 'GRF_PARAM_TEST', NULL, 'PAPERCUT_ACTIF=1;', 'varchar(max)', SYSDATETIME())
            """, ("@g", Greffe));
        var retenir = await EcranImpressions.AgirAsync(pont, Greffe, new GesteImpressionsVue(EcranImpressions.Retenir, Imprimante: "ACCUEIL-ETAGE", Retenir: true));
        var e7 = await EditionAsync(b, "Pièce sept", "DOCUMENT SEPT");
        var e8 = await EditionAsync(b, "Pièce huit", "DOCUMENT HUIT");
        var (_, rRetenue) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e7, e8]));
        var groupeRetenu = rRetenue?.Ids?.FirstOrDefault() ?? "";
        var (stRetenue, retenue) = await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(groupeRetenu, null));
        var retenuesAgent = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(CONCAT(PPC_NOM_IMPRIMANTE, ':', PPC_NB_DOCUMENTS, ':', PPC_NB_FEUILLES), ',') FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Agent));
        var j1 = int.Parse(await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(PPC_ID_PPC), 0) FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Agent)), CultureInfo.InvariantCulture);
        var pdfRetenu = await Octets(b.Greffe.Connexion, "SELECT PPC_FICHIER FROM commun.PAPERCUT WHERE PPC_ID_PPC = @id", ("@id", j1));
        // Le jumeau : PaperCut actif, mais aucune retenue sur FANTOME-1 -- l'envoi sort directement.
        var (_, direct) = await Poster(http, RoutesImpression.Relancer, new RelanceLot(groupeErreur, true));
        exiger(retenir.Fait && stRetenue == HttpStatusCode.OK && retenue is { Fait: true, Avertissement: false } && retenue.Message.Contains("PaperCut")
               && Envois(dossier, "ACCUEIL-ETAGE").Length == 2 && retenuesAgent == "ACCUEIL-ETAGE:2:2" && Mots(pdfRetenu) == "SEPT,HUIT"
               && await ColonneAsync(b, e7, "DMNED_PHASE_TRAITEMENT") == "E" && direct is { Fait: true } && !direct.Message.Contains("PaperCut")
               && Envois(dossier, "FANTOME-1").Length == 2,
            $"SED-007 CA01 : PaperCut actif et l'agent qui retient sur ACCUEIL-ETAGE, l'impression de sa file y est RETENUE (rien ne sort, le PDF attend) ; sur une imprimante où il ne retient pas, elle sort ({retenue?.Message})");

        var e11 = await EditionAsync(b, "Pièce onze", "DOCUMENT ONZE");
        var (_, rRetenue2) = await Poster(http, RoutesImpression.MettreEnFile, new MiseEnFile("FILE_BANC", [e11]));
        await Poster(http, RoutesImpression.ImprimerFile, new ImpressionFile(rRetenue2?.Ids?.FirstOrDefault() ?? "", null));
        var j2 = int.Parse(await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(PPC_ID_PPC), 0) FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Agent)), CultureInfo.InvariantCulture);
        var idAutre = int.Parse(await Valeur(b.Greffe.Connexion, "SELECT PPC_ID_PPC FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Autre)), CultureInfo.InvariantCulture);
        var (stAttente, attente) = await Lire<ImpressionsEnAttente>(http, RoutesImpression.EnAttente);
        var vueAttente = (await EcranImpressions.LireAsync(pont, Greffe)).Attente;
        exiger(stAttente == HttpStatusCode.OK && attente is { Actif: true } && string.Join(",", attente.Impressions.Select(i => i.Id)) == $"{j1},{j2}"
               && attente.Impressions.All(i => i.Imprimee is null && !i.NePasImprimer)
               && attente.Imprimantes.Any(i => i is { Physique: "ACCUEIL-ETAGE", Retenir: true, EnAttente: 2 })
               && attente.Imprimantes.Any(i => i is { Physique: "FANTOME-1", Retenir: false }) && attente.Imprimantes.All(i => i.Physique != "AMITEL-MSP")
               && vueAttente is { Mode: EcranImpressions.Serveur, Valeur.Impressions.Length: 2 },
            $"SED-007 CA02 : mes impressions en attente (pas celles d'un autre agent), et les imprimantes partagées où je retiens -- sans celle d'Amitel pour un agent du greffe ({string.Join(",", attente?.Impressions.Select(i => i.Id) ?? [])})");

        var etat9 = await EtatAsync(b);
        var mSansNom = await Refus(http, RoutesImpression.Liberer, new LiberationImpressions(" ", [j1]));
        var mAucune = await Refus(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", []));
        var mAutre = await Refus(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [j1, idAutre]));
        exiger(mSansNom == MessagesImpression.SansImprimante && mAucune.Contains("Aucune impression choisie") && mAutre.Contains("n'est pas une des vôtres")
               && await EtatAsync(b) == etat9,
            $"SED-007 CA04 : sans imprimante, sans choix, ou avec l'impression d'un autre agent, rien ne sort et rien n'est écrit ({mSansNom} | {mAutre})");

        // Liberer la premiere seulement : elle sort, l'autre est ecartee (CONTRE-EPREUVE du lot).
        var (stLiberer, liberer) = await Poster(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [j1]));
        var envois3 = Envois(dossier, "ACCUEIL-ETAGE");
        var sortie = envois3.Length == 3 ? await File.ReadAllBytesAsync(envois3[2]) : null;
        var etatRetenues = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(CONCAT(PPC_ID_PPC, ':', PPC_NE_PAS_IMPRIMER, ':', CASE WHEN PPC_DATE_IMPRESSION IS NULL THEN 'attend' ELSE 'sortie' END), ',') WITHIN GROUP (ORDER BY PPC_ID_PPC) FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Agent));
        exiger(stLiberer == HttpStatusCode.OK && liberer is { Fait: true } && sortie is not null && pdfRetenu is not null && sortie.SequenceEqual(pdfRetenu)
               && etatRetenues == $"{j1}:0:sortie,{j2}:1:attend" && liberer.Message.Contains("1 autre(s) impression(s) écartée(s)")
               && await DernierJournalAsync(b) == $"a modifie|{MessagesImpression.Ecran}|{j1}|demande",
            $"SED-007 CA03 : libérer une impression la fait sortir sur l'imprimante partagée, telle qu'elle était retenue ; l'autre est écartée et ne sort pas ; au journal ({liberer?.Message} ; {etatRetenues})");

        var mDeja2 = await Refus(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [j1]));
        var (stReimprimer, _) = await Poster(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [j1], Reimprimer: true));
        var (stJ2, _) = await Poster(http, RoutesImpression.Liberer, new LiberationImpressions("ACCUEIL-ETAGE", [j2]));
        var etatRetenues2 = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(CONCAT(PPC_ID_PPC, ':', PPC_NE_PAS_IMPRIMER, ':', CASE WHEN PPC_DATE_IMPRESSION IS NULL THEN 'attend' ELSE 'sortie' END), ',') WITHIN GROUP (ORDER BY PPC_ID_PPC) FROM commun.PAPERCUT WHERE PPC_UTILISATEUR = @u", ("@u", Agent));
        exiger(mDeja2 == MessagesImpression.DejaImprimee && stReimprimer == HttpStatusCode.OK && stJ2 == HttpStatusCode.OK
               && Envois(dossier, "ACCUEIL-ETAGE").Length == 5 && etatRetenues2 == $"{j1}:1:sortie,{j2}:0:sortie",
            $"SED-007 CA03 : une impression déjà sortie ne ressort que confirmée (« {MessagesImpression.DejaImprimee} ») ; l'écartée se libère ensuite ({etatRetenues2})");
    }
}
