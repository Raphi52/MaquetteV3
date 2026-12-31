using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Contrats.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

// ============================================================ LE BANC DES COURRIERS ET DES ETIQUETTES (lot 9 du plan-78e3a1ea, 20/12/2026)
// TRA-013 (ecrire un courrier libre ou un courrier type a partir d'un dossier) et TRA-014 (editer des etiquettes pour les declarations et
// les instances), R\carnet\socle-transverse.json. Un controle par critere, qui cite son id ; les criteres sont numerotes par le lot d'apres
// RIG v2 (le carnet n'est pas sur ce poste) : a recaler sur le carnet (docs\reconstruction\transverse-courriers.md).
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si le code etait faux :
//   - dix modeles de courrier : actifs et inactifs, d'une instance, d'une PC, d'une instance de prevention, sans parametre, parametre absent,
//     etat Crystal, maquette sans .docx -- une liste qui ne filtre pas, ou qui propose un courrier que la V3 ne produit pas ;
//   - les VRAIES maquettes de RIG_DEV (LOT2_DMDE_PROVISION, LOT2_COURRIER_LIBRE, LOT1_CDIV, Maquettes/) : sans l'extracteur de l'instance ou du
//     dossier RCS, le PDF sort sans numero de role, sans nom, sans SIREN ;
//   - le courrier libre avec un « + », un « % », un « € » et deux lignes : un texte non encode sortirait abime ;
//   - trois parties dont une sans mode de presentation (pas d'etiquette dans RIG v2), des inscriptions de la veille, 25 inscriptions d'un jour
//     (une planche de plusieurs pages) ;
//   - trois agents : tous les droits, COURRIER_D seul, aucun.
// LA BARRE « ECRIRE » DU PLAN DE TRAVAIL (lot 23, BarreDuPlanAsync) : la vraie session du plan de travail (Pont/PlanTravailActions.cs) ouvre
// le dossier RCS et l'instance du jeu, et chaque clic sur un courrier passe par les routes ci-dessus ; rouge si la barre redigeait encore le
// courrier en texte, sur le poste (contre-epreuve : docs\reconstruction\transverse-courriers.md).
// SED-015 CA05 (lot 35, HeureDuGreffeAsync) : un courrier ecrit pour un greffe de Mayotte a 21:30 UTC est date du lendemain 00:30, son heure.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 950 000 et plus.
// « TransverseCourriersCheck.exe --copie-dev <dossier> [instance] [jour] » : un courrier type et deux planches depuis la COPIE DE DEV
// (%LOCALAPPDATA%\RigV3\donnees-dev.json, lue en SELECT seul, recopiee dans une base jetable), ecrits en PDF dans <dossier>.

var echecs = new List<string>();
var reussis = 0;
void Exiger(bool ok, string quoi)
{
    if (ok) { reussis++; Console.WriteLine("  ok     " + quoi); }
    else { echecs.Add(quoi); Console.WriteLine("  ECHEC  " + quoi); }
}

var copieDev = Array.IndexOf(args, "--copie-dev");
try
{
    if (copieDev >= 0)
        await Banc.CopieDevAsync(Exiger, args.ElementAtOrDefault(copieDev + 1) ?? Path.Combine(Path.GetTempPath(), "courriers-copie-dev"),
                                 int.Parse(args.ElementAtOrDefault(copieDev + 2) ?? "489949", CultureInfo.InvariantCulture),
                                 args.ElementAtOrDefault(copieDev + 3) ?? "2026-12-14");
    else await Banc.JouerAsync(Exiger);
}
catch (Exception e)
{
    echecs.Add("exception : " + e);
    Console.WriteLine(e);
}
Console.WriteLine();
Console.WriteLine($"TransverseCourriersCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9391", Agent = "banc.courriers", TypeSeul = "banc.typeseul", Lecteur = "banc.lecteur";
    private const int Instance = 3950101, InstancePrevention = 3950102, InstanceSansPartie = 3950103, DossierRcs = 3950201, AffaireInstance = 3955001, ProcedureDeLInstance = 3956001;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Texte(UglyToad.PdfPig.Content.Page page) => string.Join(" ", page.GetWords().Select(w => w.Text));

    /// <summary>Sans blancs, pour comparer un texte a celui d'un PDF (les mots y sont poses un a un).</summary>
    private static string Serre(string s) => Regex.Replace(s, @"\s+", "");

    private static string TexteDuPdf(byte[] pdf)
    {
        using var lu = PdfDocument.Open(pdf);
        return string.Join("\n", lu.GetPages().Select(Texte));
    }

    private static int Pages(byte[] pdf)
    {
        using var lu = PdfDocument.Open(pdf);
        return lu.NumberOfPages;
    }

    private sealed record Bases(BaseJetable Commune, BaseJetable Greffe) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            // Un 500 ne dit que son identifiant de suivi : sa cause est au journal des erreurs, qui part avec la base.
            Console.WriteLine("INFO  : erreurs techniques du serveur : " + await Valeur(Commune.Connexion, "SELECT ISNULL(STRING_AGG(CAST(m.Message AS nvarchar(max)), CHAR(10)), N'aucune') FROM (SELECT DISTINCT LEFT(Message, 400) AS Message FROM soc.ErreurTechnique) AS m"));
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

    // ================================================================ LES BASES

    /// <summary>Les deux bases (commune, greffe), le greffe au catalogue, ses agents et leurs droits, et les tables V2 lues et ecrites.</summary>
    private static async Task<Bases> PreparerAsync()
    {
        var racine = RacineDepot();
        var commune = await BaseJetable.CreerAsync("CourriersCommune");
        var greffe = await BaseJetable.CreerAsync("CourriersGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'COU', N'Courrier');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_COURRIERS', 'Banc : courriers et étiquettes'), ('BANC_TYPE', 'Banc : COURRIER_D seul'),
                                                       ('BANC_LECTURE', 'Banc : aucun droit');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Courriers', 'BCOU'), (@t, 'Type', 'BTYP'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role)
            SELECT Id, CASE CompteWindows WHEN @a THEN 'BANC_COURRIERS' WHEN @t THEN 'BANC_TYPE' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
            SELECT v.Code, v.Libelle, 'DLL' FROM (VALUES ('COURRIER', 'Edition - Courrier vide'), ('COURRIER_D', 'Edition - Courriers divers'),
                ('JREG', 'Editer registres et étiquettes du judiciaire'), ('RETIQ1', 'Edition des étiquettes des inscriptions du RCS'),
                ('POOL_EDIT', 'File des éditions')) v (Code, Libelle)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_COURRIERS', 'COURRIER'), ('BANC_COURRIERS', 'COURRIER_D'),
                ('BANC_COURRIERS', 'JREG'), ('BANC_COURRIERS', 'RETIQ1'), ('BANC_COURRIERS', 'POOL_EDIT'), ('BANC_TYPE', 'COURRIER_D');
            """, ("@g", Greffe), ("@a", Agent), ("@t", TypeSeul), ("@l", Lecteur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc des courriers"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 lues et ecrites, aux types de RIG_DEV.
        await Executer(greffe.Connexion, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3950001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_NB_PAGE int NULL);
            CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(255) NULL, MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL);
            CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
                PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
                PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
                PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
                PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
            CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL,
                R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
            CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
                R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_ID_PRMED int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PRMED_CODE varchar(40) NOT NULL,
                PRMED_LIBELLE varchar(255) NULL, PRMED_LIBELLE_DOCUMENT varchar(255) NULL, PRMED_TYPE_GENERATION varchar(32) NULL,
                PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
                PRMED_IMPRESSION bit NULL, PRMED_AFFICHER_AVANT_IMPRESSION bit NULL, PRMED_LOT varchar(255) NULL);
            -- La demande COURRIER du courrier (lot 24) : son arrivee et la ligne du rapport, aux types de RIG_DEV (ceux du banc
            -- TransverseArriveesCheck), et les compteurs DMD et ARRD.
            DBCC CHECKIDENT(N'rcs.Arrivee', RESEED, 3953000) WITH NO_INFOMSGS;
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
            VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), N'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3950501, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_DATE_CREATION datetime NULL, DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL,
                DMNED_CODE_MAQUETTE varchar(40) NULL, DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_LIBELLE_SOURCE varchar(255) NULL, DMNED_IMPRESSION bit NULL,
                DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL, DMNED_CODE_PROCESSUS varchar(40) NULL,
                DMNED_UTILISATEUR varchar(32) NULL, DMNED_ENVOI_PAR_MAIL bit NULL,
                -- Le canal courriel (lot 24) et ce que la liste « Documents produits » et son verdict de suppression lisent (bancs des lots 12 et 14).
                DMNED_EMAIL_TYPE varchar(40) NULL, DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(max) NULL, DMNED_EMAIL_SUJET varchar(200) NULL,
                DMNED_EMAIL_CORPS varchar(4000) NULL, DMNED_ID_EMAIL_ENVOYE int NULL, DMNED_TYPE_PAPIER varchar(50) NULL, DMNED_NUM_GROUPE varchar(40) NULL,
                DMNED_NUM_ORDRE_GROUPE int NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_ID_INFDS int NULL,
                DMNED_ENVOI_AU_COFFRE bit NULL, DMNED_MODE_ENVOI int NULL, DMNED_NOM_COFFRE_FORT varchar(255) NULL, DMNED_CODE_CFECP varchar(20) NULL,
                DMNED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL, DMNED_TYPE_DOCUMENT varchar(10) NULL, DMNED_NUM_LRAR varchar(50) NULL,
                DMNED_ID_DMNED_REEDITEE int NULL, DMNED_DATE_PRE_EMISSION datetime NULL, DMNED_DATE_PRE_GENERATION datetime NULL,
                DMNED_INTERLOCUTEUR varchar(50) NULL, DMNED_ETAT_EMISSION varchar(5) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(3954001, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NULL,
                DMEEE_TYPE varchar(40) NULL, DMEEE_SUJET varchar(200) NULL, DMEEE_CORPS varchar(4000) NULL, DMEEE_FROM varchar(200) NULL,
                DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL, DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL,
                DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_RETRY int NULL, DMEEE_DATE_RETRY datetime NULL,
                DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL, DMEEE_DATE_ANNULATION datetime NULL, DMEEE_AUTEUR_ANNULATION varchar(50) NULL);
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(50) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DETD_ID_DMNED int NOT NULL,
                DETD_SIREN varchar(9) NULL, DETD_IDENUM_ID varchar(50) NULL);
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, GEIDEDE_ID_DMNED int NOT NULL);
            CREATE TABLE v2.DEMAT_CFEC (CFEC_ID int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CFEC_GUID_DOCUMENT uniqueidentifier NULL);
            CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY, LRARI_TYPE_DATE varchar(20) NULL, LRARI_DATE_RECEPTION datetime NULL);
            -- Les modeles de courriel du greffe (v2.EMAIL_MODEL, ceux du tableau des editions), dont un reserve a Amitel.
            CREATE TABLE v2.EMAIL_MODEL (EMAILMOD_TYPE varchar(40) NOT NULL PRIMARY KEY, EMAILMOD_LIBELLE_ECRAN varchar(255) NULL, EMAILMOD_ONLY_AMITEL bit NULL);
            INSERT INTO v2.EMAIL_MODEL VALUES ('COURRIER_RCS', 'Courrier du registre', 0), ('AMITEL_SEUL', 'Réservé à Amitel', 1);
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du Tribunal de Commerce de Grenoble', 'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE',
                'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE', 'Palais de Justice Place Firmin Gautier CS 90150 - 38019 GRENOBLE CEDEX 1',
                '04.56.58.50.50', '04.56.58.50.00', 'Place Firmin Gautier');
            INSERT INTO v2.CODE_GREFFE VALUES ('9391', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            """);
        return new Bases(commune, greffe);
    }

    private static async Task<WebApplication> ServeurAsync(Bases b, TimeProvider? horloge = null)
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
            if (horloge is not null) s.Services.AddSingleton(horloge);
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

    /// <summary>Une maquette et son document .docx dans la GED.</summary>
    private static async Task MaquetteAsync(string greffe, string code, byte[] docx)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(greffe, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, 'docx', @f, @nom, 'MAQUETTE.MQTT_NUM_DOCUMENT_DOCX', 'banc', SYSDATETIME());
            INSERT INTO v2.MAQUETTE (MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX) VALUES (@c, @c, @n);
            """, ("@n", numero), ("@f", Zip($"maquette{code}.docx", docx)), ("@nom", $"maquette{code}.docx"), ("@c", code));
    }

    private static byte[] MaquetteReelle(string code) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Maquettes", code + ".docx"));

    /// <summary>
    /// La maquette du COURRIER LIBRE telle qu'un greffe la complete pour la V3 : celle de RIG_DEV (LOT2_COURRIER_LIBRE) n'a pas de champ pour le
    /// corps (RIG v2 le fait ecrire dans Word) ; celle-ci a le champ « Courrier-Courrier-Texte » apres la formule d'appel.
    /// </summary>
    private static byte[] MaquetteLibre()
    {
        static string Champ(string nom)
            => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
               + $"<w:r><w:instrText xml:space=\"preserve\"> MERGEFIELD {SecurityElement.Escape(nom)} \\* MERGEFORMAT </w:instrText></w:r>"
               + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
               + $"<w:r><w:t>«{SecurityElement.Escape(nom)}»</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        static string P(string contenu) => $"<w:p>{contenu}</w:p>";
        static string T(string t) => $"<w:r><w:t xml:space=\"preserve\">{SecurityElement.Escape(t)}</w:t></w:r>";
        var corps = P(Champ("DesignationDestinataire")) + P(Champ("AdresseDestinataire"))
                    + P(T("N°Rôle : ") + Champ("TableStart:Instance") + Champ("Instance-Instance-n°derôle") + T(" ")
                        + Champ("Instance-Instance-nomcourantdudossier") + Champ("TableEnd:Instance"))
                    + P(Champ("VilleMin") + T(", le ") + Champ("TableStart:Info_general_sur_la_demande")
                        + Champ("Infogeneralsurlademande-Infogeneralsurlademande-DateenClair") + Champ("TableEnd:Info_general_sur_la_demande"))
                    + P(T("Madame, Monsieur, Maître"))
                    + P(Champ("TableStart:Courrier") + Champ("Courrier-Courrier-Texte") + Champ("TableEnd:Courrier"))
                    + P(T("Le Greffier"));
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Partie(string nom, string contenu)
            {
                using var e = z.CreateEntry(nom).Open();
                e.Write(Encoding.UTF8.GetBytes(contenu));
            }
            Partie("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Partie("_rels/.rels", """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Partie("word/document.xml", """<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>"""
                + corps + """<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1417" w:right="1417" w:bottom="1417" w:left="1417"/></w:sectPr></w:body></w:document>""");
        }
        return m.ToArray();
    }

    /// <summary>Le jeu du banc : parametres, modeles, instances, parties, dossier RCS et inscriptions.</summary>
    private static async Task JeuAsync(Bases b)
    {
        await MaquetteAsync(b.Greffe.Connexion, "LOT2_DMDE_PROVISION", MaquetteReelle("LOT2_DMDE_PROVISION"));
        await MaquetteAsync(b.Greffe.Connexion, "LOT2_COURRIER_LIBRE", MaquetteReelle("LOT2_COURRIER_LIBRE"));
        await MaquetteAsync(b.Greffe.Connexion, "LOT1_CDIV", MaquetteReelle("LOT1_CDIV"));
        await MaquetteAsync(b.Greffe.Connexion, "BANC_COURRIER_LIBRE", MaquetteLibre());
        await LiensDuJeu.PoserAsync(b.Greffe.Connexion, () => Executer(b.Greffe.Connexion, """
            INSERT INTO v2.MAQUETTE (MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX) VALUES ('BANC_SANS_DOCX', 'sans document', NULL),
                ('3801_ETIQUETTES_INST', 'Crystal', NULL);
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_CODE_ENTITE_SOURCE,
                PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_LOT) VALUES
                ('DMDE_PROVISION', 'demande provision courrier divers', 'FUSION_RIG', 'LOT2_DMDE_PROVISION', 'INSTANCE', 'EDIT_INS', 1, 0, 'IMP_USER'),
                ('COURR_LIBRE', 'courrier libre courrier divers', 'FUSION_RIG', 'BANC_COURRIER_LIBRE', 'INSTANCE', 'EDIT_INS', 1, 1, NULL),
                ('FICHE_INSTANCE', 'fiche instance', 'FUSION_RIG', 'LOT2_COURRIER_LIBRE', 'INSTANCE', 'EDIT_INS', 0, 0, NULL),
                ('COURRIER_DIV', 'Courrier Divers RCS', 'FUSION_RIG', 'LOT1_CDIV', 'DOSSIER_RCS', 'EDIT_CDIV', 1, 0, NULL),
                ('ETIQ_CRYSTAL', 'Étiquettes d''instances', 'FUSION_CRYSTAL', '3801_ETIQUETTES_INST', NULL, NULL, 1, 0, NULL),
                ('PARAM_SANSDOCX', 'sans docx', 'FUSION_RIG', 'BANC_SANS_DOCX', 'INSTANCE', 'EDIT_INS', 1, 0, NULL);
            INSERT INTO jeu.CourrierJudiciaireV2 (COUJU_CODE, COUJU_LIBELLE, COUJU_CODE_PRMED, COUJU_WITH_DEST, COUJU_ACTIF, COUJU_TYPE_ENTITE) VALUES
                ('DEM_PROVI', 'Demande de Provision', 'DMDE_PROVISION', 1, 1, 'INSTANCE'),
                ('COU_LIBRE', 'Courrier libre', 'COURR_LIBRE', 1, 1, 'INSTANCE'),
                ('FICHE_INST', 'Fiche Instance', 'FICHE_INSTANCE', 0, 1, 'INSTANCE'),
                ('INACTIF', 'Modèle inactif', 'DMDE_PROVISION', 1, 0, 'INSTANCE'),
                ('CDF', 'Certif_FAillite', 'CERT_FAILLI', 1, 1, 'PROCEDURE_COLLECTIVE'),
                ('PREV', 'Courrier de prévention', 'DMDE_PROVISION', 1, 1, 'INSTANCE_PREVENTION'),
                ('CRYSTAL', 'État Crystal', 'ETIQ_CRYSTAL', 1, 1, 'INSTANCE'),
                ('SANSDOCX', 'Sans document Word', 'PARAM_SANSDOCX', 1, 1, 'INSTANCE'),
                ('SANSPARAM', 'Sans paramètre', NULL, 1, 1, 'INSTANCE'),
                ('ABSENT', 'Paramètre absent', 'PARAM_ABSENT', 1, 1, 'INSTANCE');
            INSERT INTO jeu.PreventionV2 (PREVE_ID_PREVE, PREVE_NUM_PRV) VALUES (77, '2025PV0077');
            INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_ENROLEMENT, INSTN_NUM_REP_GENERAL, INSTN_ID_PREVE) VALUES (3950101, '2025R09001', 'La SAS BANC DEMANDE # Monsieur Jean DUPONT', '20250310', 'RG9001', NULL),
                (3950102, '2025R09002', 'PREVENTION BANC', '20250311', NULL, 77), (3950103, '2025R09003', 'SANS PARTIE', NULL, NULL, NULL);
            INSERT INTO jeu.AvocatNommeV2 (MNDTR_ID_MNDTR, MNDTR_CIVILITE, MNDTR_NOM) VALUES (3950601, 'ME', 'Paul POSTULANT'), (3950602, 'ME', 'Alain PLAIDANT');
            INSERT INTO jeu.ModePresentationV2 (R_MODEPRESEN_VALEUR, R_MODEPRESEN_DEVELOPPE_EDIT) VALUES ('R', 'représenté par'), ('P', 'comparant en personne');
            INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_MODE_PRESENTATION) VALUES (3950701, 3950101, 2, 'MR', 'Jean DUPONT', 'F', NULL, NULL, 'P'),
                (3950702, 3950101, 1, 'SAS', 'BANC DEMANDE', 'D', 3950601, 3950602, 'R'),
                (3950703, 3950101, 3, '', 'SANS MODE', 'I', NULL, NULL, NULL),
                (3950704, 3950102, 1, 'ME', 'PREV PARTIE', 'D', NULL, NULL, 'P');
            INSERT INTO rcs.TypeInscriptionRegistre (Code, LibelleEdition) VALUES ('I', 'immatriculation'), ('M', 'modification');
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
                (3950401, '12', 'RUE', 'DU BANC', '38000', 'GRENOBLE', 'FRA'),
                (3950402, '1', 'RUE', 'ANCIENNE', '38000', 'GRENOBLE', 'FRA'),
                (3950403, '5', 'AV', 'DU SIEGE', '38100', 'GRENOBLE', 'FRA');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3950301, 'Morale'), (3950302, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
                (3950301, 3950301, 3950401, '418900002', NULL, 'BANC RCS', 'SAS'),
                (3950302, 3950302, 3950402, '418900010', NULL, 'BANC SIEGE', 'SAS');
            SET IDENTITY_INSERT rcs.Identite OFF;
            -- Un siege transfere (lot 18) : la fiche entreprise garde l'ancienne adresse, l'etablissement siege (SPM) porte la nouvelle.
            INSERT INTO rcs.Etablissement (IdDossier, TypeAdresse, EstSupprime, IdAdresse, Ordre) VALUES (3950202, 'SPM', 0, 3950403, 1), (3950202, 'SPM', 1, 3950402, 0);
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3950201, 3950301, 'B1', '2020B09002', '418900002', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
                (3950202, 3950302, 'B1', '2020B09003', '418900010', '20200116', 'C', 0, '20200116', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
            INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (3950801, 'F26/000002', 'M', '20261214 15:10'), (3950802, 'F26/000001', 'I', '20261214 09:00'),
                (3950803, 'F26/000099', 'M', '20261213 17:00');
            SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            INSERT INTO rcs.Action (IdDossier, IdInscriptionRegistre, CodeProcessus, EtatAction)
            SELECT 3950201, Id, 'M2', '2' FROM rcs.InscriptionRegistre;
            -- 25 inscriptions du 15/12/2026 : une planche de plusieurs pages.
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
            INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite)
            SELECT 3950900 + n, 'F26/0010' + RIGHT('0' + CONVERT(varchar(2), n), 2), 'M', DATEADD(minute, n, CONVERT(datetime, '20261215 08:00'))
            FROM (SELECT TOP (25) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.objects) AS x;
            SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            """));
        // L'affaire de l'instance (lot 24) : la demande COURRIER d'un courrier de l'instance y est rattachee, comme ses demandes judiciaires.
        await Executer(b.Greffe.Connexion, """
            ALTER TABLE v2.GED_RIG ADD GDRG_GUID_VIDIGED uniqueidentifier NULL;
            """);
        await Executer(b.Greffe.Connexion, "SET IDENTITY_INSERT rcs.Affaire ON; INSERT INTO rcs.Affaire (Id, IdV2) VALUES (@a, @a); SET IDENTITY_INSERT rcs.Affaire OFF;", ("@a", AffaireInstance));
        await Executer(b.Greffe.Connexion, "IF NOT EXISTS (SELECT 1 FROM pcol.TypeProcedure WHERE Code = '14') INSERT INTO pcol.TypeProcedure (Code) VALUES ('14'); SET IDENTITY_INSERT pcol.ProcedureCollective ON; INSERT INTO pcol.ProcedureCollective (Id, IdIdentite, NumeroProcedure, Etat, TypeProcedure, NomAffaire) SELECT @p, MIN(Id), '2020RJ9001', '1', '14', 'AFFAIRE DU BANC' FROM rcs.Identite; SET IDENTITY_INSERT pcol.ProcedureCollective OFF;", ("@p", ProcedureDeLInstance));
        await Executer(b.Greffe.Connexion, "UPDATE jeu.InstanceV2 SET INSTN_ID_AFFRE = @a, INSTN_ID_PRCLL = @p WHERE INSTN_ID_INSTN = @i;", ("@a", AffaireInstance), ("@p", ProcedureDeLInstance),
            ("@i", Instance));
    }

    private static async Task<int> CompterAsync(Bases b, string table)
        => int.Parse(await Valeur(b.Greffe.Connexion, $"SELECT COUNT(*) FROM {table}"), CultureInfo.InvariantCulture);

    private static async Task<(HttpStatusCode Statut, string Corps)> EcrireAsync(HttpClient http, DemandeCourrier d)
    {
        var reponse = await http.PostAsJsonAsync(RoutesCourriers.EcrirePour(Greffe), d, Json);
        return (reponse.StatusCode, await reponse.Content.ReadAsStringAsync());
    }

    private static ResultatGeste? Resultat(string corps)
    {
        try { return JsonSerializer.Deserialize<ResultatGeste>(corps, Json); } catch (JsonException) { return null; }
    }

    private static async Task<(HttpStatusCode Statut, PlancheEtiquettes? Planche, string Corps)> EtiquettesAsync(HttpClient http, DemandeEtiquettes d)
    {
        var reponse = await http.PostAsJsonAsync(RoutesCourriers.EtiquettesPour(Greffe), d, Json);
        var corps = await reponse.Content.ReadAsStringAsync();
        PlancheEtiquettes? p = null;
        if (reponse.IsSuccessStatusCode) p = JsonSerializer.Deserialize<PlancheEtiquettes>(corps, Json);
        return (reponse.StatusCode, p, corps);
    }

    private static async Task<byte[]?> DocumentAsync(HttpClient http, int id)
        => (await http.GetFromJsonAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(Greffe, id), Json))?.Contenu;

    private static async Task<Dictionary<string, string>> EditionAsync(Bases b, int id)
    {
        await using var cn = new SqlConnection(b.Greffe.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        var valeurs = new Dictionary<string, string>();
        if (await r.ReadAsync())
            for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!;
        return valeurs;
    }

    private static async Task<CourriersProposes?> ModelesAsync(HttpClient http, string entite, int id)
    {
        var reponse = await http.GetAsync(RoutesCourriers.ModelesPour(Greffe, entite, id.ToString(CultureInfo.InvariantCulture)));
        return reponse.IsSuccessStatusCode ? await reponse.Content.ReadFromJsonAsync<CourriersProposes>(Json) : null;
    }

    // ================================================================ LE BANC

    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        await using var b = await PreparerAsync();
        await JeuAsync(b);
        var horloge = new HorlogeBanc();
        await using var app = await ServeurAsync(b, horloge);
        var http = Client(app, Agent);
        var typeSeul = Client(app, TypeSeul);
        var lecteur = Client(app, Lecteur);

        Console.WriteLine("TRA-013 : écrire un courrier libre ou un courrier type à partir d'un dossier");

        // CA01 : la liste des courriers d'un dossier = les modeles ACTIFS de son type d'entite.
        var liste = await ModelesAsync(http, "INSTANCE", Instance);
        var codes = liste?.Modeles.Select(m => m.Code).ToArray() ?? [];
        exiger(liste is not null && codes.ToHashSet().SetEquals(["COU_LIBRE", "DEM_PROVI", "FICHE_INST", "CRYSTAL", "SANSDOCX", "SANSPARAM", "ABSENT"]),
               $"TRA-013 CA01 : l'instance propose ses seuls modèles actifs de type INSTANCE, ni inactif, ni de PC, ni de prévention ({string.Join(", ", codes)})");
        exiger(Array.IndexOf(codes, "COU_LIBRE") < Array.IndexOf(codes, "DEM_PROVI") && liste!.Modeles.Single(m => m.Code == "COU_LIBRE").Libre
               && !liste.Modeles.Single(m => m.Code == "FICHE_INST").AvecDestinataire && liste.Dossier.Contains("2025R09001"),
               "TRA-013 CA01 : rangés par libellé, le courrier libre marqué « libre », le modèle sans destinataire marqué, le dossier nommé");
        var prevention = await ModelesAsync(http, "INSTANCE", InstancePrevention);
        exiger(prevention?.Modeles.Any(m => m.Code == "PREV") == true && !codes.Contains("PREV"),
               "TRA-013 CA01 : une instance ouverte dans une prévention propose aussi les modèles INSTANCE_PREVENTION (pas l'autre)");

        // CA02 : un courrier que la V3 ne produit pas est liste avec son motif, et refuse sans rien ecrire.
        string? Motif(string code) => liste?.Modeles.FirstOrDefault(m => m.Code == code)?.NonProduit;
        exiger(Motif("DEM_PROVI") is null && Motif("COU_LIBRE") is null && Motif("FICHE_INST") is null,
               "TRA-013 CA02 : les modèles à maquette Word sont produisibles (aucun motif)");
        exiger(Motif("CRYSTAL")?.Contains("FUSION_CRYSTAL") == true && Motif("SANSDOCX")?.Contains("pas de document Word") == true
               && Motif("SANSPARAM")?.Contains("n'a pas de Code de Paramètre Edition") == true
               && Motif("ABSENT")?.Contains("Le paramètre d'édition PARAM_ABSENT n'existe pas dans ce greffe") == true,
               $"TRA-013 CA02 : chaque modèle non produit dit pourquoi ({Motif("CRYSTAL")} | {Motif("SANSDOCX")} | {Motif("SANSPARAM")} | {Motif("ABSENT")})");
        var avant = await CompterAsync(b, "v2.DEMANDE_EDITION");
        var (sCrystal, cCrystal) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "CRYSTAL", "Maître X", "1 rue X\n38000 GRENOBLE"));
        exiger(sCrystal == HttpStatusCode.UnprocessableEntity && Resultat(cCrystal)?.Message.Contains("FUSION_CRYSTAL") == true
               && await CompterAsync(b, "v2.DEMANDE_EDITION") == avant,
               $"TRA-013 CA02 : écrire un courrier non produit est refusé, rien n'est écrit ({(int)sCrystal})");
        var (sInactif, _) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "INACTIF", "Maître X", "1 rue X"));
        exiger(sInactif == HttpStatusCode.UnprocessableEntity, "TRA-013 CA02 : un modèle inactif ne s'écrit pas (422)");

        // CA03 (CONTROLE CLE) : un courrier TYPE ecrit depuis l'instance, son PDF produit par le moteur commun.
        var journalAvant = await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal");
        var (sType, cType) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI", "Maître Paul POSTULANT",
                                                                          "3 rue du Palais\n38000 GRENOBLE"));
        var rType = Resultat(cType);
        var edition = rType?.Editions.FirstOrDefault();
        exiger(sType == HttpStatusCode.OK && rType is { Fait: true } && edition is { Produite: true, IdEdition: > 0 },
               $"TRA-013 CA03 : le courrier type est écrit et son document produit ({(int)sType} « {rType?.Message} »)");
        var pdfType = edition is null ? null : await DocumentAsync(http, edition.IdEdition);
        var texteType = pdfType is null ? "" : Serre(TexteDuPdf(pdfType));
        exiger(texteType.Contains(Serre("2025R09001")) && texteType.Contains(Serre("La SAS BANC DEMANDE # Monsieur Jean DUPONT"))
               && texteType.Contains(Serre("Maître Paul POSTULANT")) && texteType.Contains(Serre("3 rue du Palais")) && texteType.Contains(Serre("38000 GRENOBLE"))
               && texteType.Contains(Serre("DEMANDE DE PROVISION")) && texteType.Contains(Serre("DE GRENOBLE")),
               "TRA-013 CA03 : le PDF relu porte le n° de rôle, le nom de l'instance, le destinataire, son adresse et le corps du modèle de RIG_DEV");
        var ligne = edition is null ? [] : await EditionAsync(b, edition.IdEdition);
        exiger(ligne.GetValueOrDefault("DMNED_LIBELLE_DOCUMENT") == "Demande de Provision" && ligne.GetValueOrDefault("DMNED_CODE_ENTITE_SOURCE") == "INSTANCE"
               && ligne.GetValueOrDefault("DMNED_VALEUR_ID_SOURCE") == "3950101" && ligne.GetValueOrDefault("DMNED_CODE_MAQUETTE") == "LOT2_DMDE_PROVISION"
               && ligne.GetValueOrDefault("DMNED_BLOC_ADRESSE_DESTINATAIRE") == "3 rue du Palais|38000 GRENOBLE"
               && ligne.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "P" && ligne.GetValueOrDefault("DMNED_NUM_DOCUMENT_EDITION").Length > 0
               && ligne.GetValueOrDefault("DMNED_LOT") == "IMP_" + Agent.ToUpperInvariant(),
               $"TRA-013 CA03 : l'édition porte le libellé du modèle, la source INSTANCE, la maquette du paramètre, le bloc adresse « | », la file du paramètre et passe « P » prête à imprimer ({string.Join(" ; ", ligne.Where(kv => kv.Key is "DMNED_LIBELLE_DOCUMENT" or "DMNED_PHASE_TRAITEMENT" or "DMNED_LOT" or "DMNED_BLOC_ADRESSE_DESTINATAIRE").Select(kv => kv.Key + "=" + kv.Value))})");
        var verbes = await Valeur(b.Greffe.Connexion, "SELECT STRING_AGG(Verbe, ',') WITHIN GROUP (ORDER BY Id) FROM soc.Journal WHERE Id > @avant AND Ecran = 'PROC_COURRIER'",
                                     ("@avant", long.Parse(journalAvant, CultureInfo.InvariantCulture)));
        exiger(verbes == "a cree,a cree,a modifie",
               $"TRA-013 CA03 : le geste va au journal des gestes : la demande COURRIER créée (lot 24), l'édition créée, puis son document produit ({verbes})");

        // CA04 : le courrier LIBRE -- son texte exige, puis imprime tel quel.
        var (sSansTexte, cSansTexte) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "COU_LIBRE", "Maître Paul POSTULANT", "3 rue du Palais"));
        exiger(sSansTexte == HttpStatusCode.UnprocessableEntity
               && Resultat(cSansTexte)?.Erreurs.Any(e => e.Champ == GesteEcran.Cle("Courrier", "Texte du courrier")) == true,
               "TRA-013 CA04 : le courrier libre sans texte est refusé, le champ « Texte du courrier » en rouge");
        const string Corps = "Ligne une + 50 % des frais\nLigne deux : 100 € réglés";
        var (sLibre, cLibre) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "COU_LIBRE", "Maître Paul POSTULANT", "3 rue du Palais", Corps));
        var rLibre = Resultat(cLibre);
        var pdfLibre = rLibre?.Editions.FirstOrDefault() is { } eLibre ? await DocumentAsync(http, eLibre.IdEdition) : null;
        var texteLibre = pdfLibre is null ? "" : TexteDuPdf(pdfLibre);
        exiger(sLibre == HttpStatusCode.OK && Serre(texteLibre).Contains(Serre("Ligne une + 50 % des frais"))
               && Serre(texteLibre).Contains(Serre("Ligne deux : 100 € réglés"))
               && texteLibre.IndexOf("une", StringComparison.Ordinal) < texteLibre.IndexOf("deux", StringComparison.Ordinal),
               $"TRA-013 CA04 : le texte saisi est imprimé tel quel, « + », « % », « € » compris, ligne par ligne ({(int)sLibre} « {rLibre?.Message} »)");
        var ligneLibre = rLibre?.Editions.FirstOrDefault() is { } el ? await EditionAsync(b, el.IdEdition) : [];
        var flux = ligneLibre.GetValueOrDefault("DMNED_NUM_DOCUMENT_FLUX") ?? "";
        exiger(ligneLibre.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "G" && flux.Length > 0
               && await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n AND GDRG_EXTENSION = 'xml'", ("@n", flux)) == "1",
               "TRA-013 CA04 : le flux du courrier libre est rangé dans la GED ; le paramètre « afficher avant impression » le met en « G »");

        // CA05 : le destinataire -- exige pour un modele qui en a un ; le document interne pour un modele sans.
        avant = await CompterAsync(b, "v2.DEMANDE_EDITION");
        var (sSansDest, cSansDest) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI"));
        var erreurs = Resultat(cSansDest)?.Erreurs.Select(e => e.Champ).ToArray() ?? [];
        exiger(sSansDest == HttpStatusCode.UnprocessableEntity && erreurs.Contains(GesteEcran.Cle("Courrier", "Destinataire"))
               && erreurs.Contains(GesteEcran.Cle("Courrier", "Adresse du destinataire")) && await CompterAsync(b, "v2.DEMANDE_EDITION") == avant,
               "TRA-013 CA05 : sans destinataire ni adresse, le courrier est refusé champ par champ, rien n'est écrit");
        var (sInterne, cInterne) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "FICHE_INST", "Monsieur IGNORE", "9 rue Ignorée"));
        var rInterne = Resultat(cInterne);
        var ligneInterne = rInterne?.Editions.FirstOrDefault() is { } ei ? await EditionAsync(b, ei.IdEdition) : [];
        var pdfInterne = rInterne?.Editions.FirstOrDefault() is { } ei2 ? await DocumentAsync(http, ei2.IdEdition) : null;
        var texteInterne = pdfInterne is null ? "" : Serre(TexteDuPdf(pdfInterne));
        exiger(sInterne == HttpStatusCode.OK && ligneInterne.GetValueOrDefault("DMNED_DESIGNATION_DESTINATAIRE") == "Document interne"
               && ligneInterne.GetValueOrDefault("DMNED_BLOC_ADRESSE_DESTINATAIRE") == "" && !texteInterne.Contains(Serre("IGNORE"))
               && !texteInterne.Contains(Serre("Document interne")) && texteInterne.Contains(Serre("2025R09001"))
               && ligneInterne.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "E",
               $"TRA-013 CA05 : un modèle sans destinataire va au document interne, sans nom ni adresse dans le PDF, émis (« E ») sans impression ({(int)sInterne})");

        // CA06 : un dossier RCS -- le courrier divers COURRIER_DIV, avec la denomination, le SIREN, la gestion et l'adresse du siege.
        var rcs = await ModelesAsync(http, "DOSSIER_RCS", DossierRcs);
        exiger(rcs?.Modeles.Select(m => m.Code).SequenceEqual(["COURRIER_DIV"]) == true && rcs.Modeles[0].NonProduit is null && rcs.Modeles[0].AvecDestinataire,
               $"TRA-013 CA06 : un dossier RCS propose le courrier divers COURRIER_DIV de PROC_COURRIER ({string.Join(", ", rcs?.Modeles.Select(m => m.Code + "/" + m.NonProduit) ?? [])})");
        var (sRcs, cRcs) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", "12 RUE DU BANC\n38000 GRENOBLE"));
        var rRcs = Resultat(cRcs);
        var pdfRcs = rRcs?.Editions.FirstOrDefault() is { } er ? await DocumentAsync(http, er.IdEdition) : null;
        var texteRcs = pdfRcs is null ? "" : Serre(TexteDuPdf(pdfRcs));
        exiger(sRcs == HttpStatusCode.OK && texteRcs.Contains(Serre("BANC RCS")) && texteRcs.Contains(Serre("418 900 002"))
               && texteRcs.Contains(Serre("2020B09002")) && texteRcs.Contains(Serre("12 RUE DU BANC")) && texteRcs.Contains(Serre("RCS GRENOBLE")),
               $"TRA-013 CA06 : le PDF du courrier divers RCS porte la dénomination, le SIREN, le n° de gestion, l'adresse du siège et « RCS GRENOBLE » ({(int)sRcs} « {rRcs?.Message} »)");
        // Le dossier au siege transfere (lot 18, parcours de bout en bout) : RIG v2 prend l'adresse de l'ETABLISSEMENT REFERENT, la fiche
        // entreprise seulement sans lui (OPE_DOSSIER_RCS.cs:122-127, FDDA 14179). Le jumeau, sans etablissement, est le controle au-dessus.
        var (sSiege, cSiege) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950202", "COURRIER_DIV", "BANC SIEGE", "5 AV DU SIEGE\n38100 GRENOBLE"));
        var pdfSiege = Resultat(cSiege)?.Editions.FirstOrDefault() is { } es ? await DocumentAsync(http, es.IdEdition) : null;
        var texteSiege = pdfSiege is null ? "" : Serre(TexteDuPdf(pdfSiege));
        exiger(sSiege == HttpStatusCode.OK && texteSiege.Contains(Serre("5 AV DU SIEGE")) && texteSiege.Contains(Serre("38100 GRENOBLE"))
               && !texteSiege.Contains(Serre("RUE ANCIENNE")),
               $"TRA-013 CA06 : un dossier dont le siège a été transféré reçoit son courrier à l'adresse de son établissement siège, pas à l'ancienne adresse de sa fiche entreprise ({(int)sSiege} ; {(texteSiege.Contains(Serre("RUE ANCIENNE")) ? "ancienne adresse imprimée" : "")})");

        // CA07 : les droits de RIG v2 et les dossiers inconnus.
        var (s403Libre, c403Libre) = await EcrireAsync(typeSeul, new DemandeCourrier("INSTANCE", "3950101", "COU_LIBRE", "Maître X", "1 rue X", "Texte"));
        var (s200Type, _) = await EcrireAsync(typeSeul, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI", "Maître X", "1 rue X"));
        exiger(s403Libre == HttpStatusCode.Forbidden && c403Libre.Contains("processus 'COURRIER'") && s200Type == HttpStatusCode.OK,
               $"TRA-013 CA07 : le courrier libre exige COURRIER (« Vous n'êtes pas autorisé à exécuter le processus 'COURRIER'. »), le courrier type COURRIER_D suffit ({(int)s403Libre}/{(int)s200Type})");
        var (s403, c403) = await EcrireAsync(lecteur, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI", "Maître X", "1 rue X"));
        exiger(s403 == HttpStatusCode.Forbidden && c403.Contains("processus 'COURRIER_D'"), $"TRA-013 CA07 : sans COURRIER_D, aucun courrier type ({(int)s403})");
        var (s404, _) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "999", "DEM_PROVI", "Maître X", "1 rue X"));
        var (s400, c400) = await EcrireAsync(http, new DemandeCourrier("MESURE", "1", "EXPERTISE", "Maître X", "1 rue X"));
        exiger(s404 == HttpStatusCode.NotFound && s400 == HttpStatusCode.BadRequest && c400.Contains("dossiers repris"),
               $"TRA-013 CA07 : un dossier absent rend 404, une entité non reprise 400 avec la liste des dossiers repris ({(int)s404}/{(int)s400})");

        await DemandeEtCanalAsync(exiger, http, b);
        await BarreDuPlanAsync(exiger, app, b);
        await HeureDuGreffeAsync(exiger, http, b, horloge);

        Console.WriteLine("TRA-014 : éditer des étiquettes pour les déclarations et les instances");
        var editionsAvant = await CompterAsync(b, "v2.DEMANDE_EDITION");

        // CA01 (CONTROLE CLE) : une etiquette par partie a mode de presentation, comme CR_SE_Etiquette.
        var (sInst, pInst, cInst) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [Instance]));
        var texteInst = pInst is null ? "" : TexteDuPdf(pInst.Pdf);
        var serreInst = Serre(texteInst);
        exiger(sInst == HttpStatusCode.OK && pInst is { Etiquettes: 2 } && serreInst.Contains(Serre("Rôle n° 2025R09001"))
               && serreInst.Contains(Serre("SAS BANC DEMANDE")) && serreInst.Contains(Serre("Demandeur — représenté par"))
               && serreInst.Contains(Serre("Postulant : ME Paul POSTULANT")) && serreInst.Contains(Serre("Plaidant : ME Alain PLAIDANT"))
               && serreInst.Contains(Serre("MR Jean DUPONT")) && serreInst.Contains(Serre("Défendeur — comparant en personne"))
               && !serreInst.Contains(Serre("SANS MODE")),
               $"TRA-014 CA01 : une étiquette par partie (rôle, partie, qualité, postulant, plaidant) ; la partie sans mode de présentation n'en a pas ({(int)sInst}, {pInst?.Etiquettes} étiquette(s)) {cInst[..Math.Min(cInst.Length, 120)]}");
        exiger(serreInst.IndexOf(Serre("BANC DEMANDE"), StringComparison.Ordinal) < serreInst.IndexOf(Serre("Jean DUPONT"), StringComparison.Ordinal)
               && pInst?.Fichier.EndsWith(".pdf", StringComparison.Ordinal) == true && pInst.Pages == 1 && Pages(pInst.Pdf) == 1,
               "TRA-014 CA01 : les parties dans leur ordre, un PDF d'une page relu par PdfPig");
        var (_, pDeux, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [InstancePrevention, Instance]));
        var serreDeux = pDeux is null ? "" : Serre(TexteDuPdf(pDeux.Pdf));
        exiger(pDeux is { Etiquettes: 3 } && serreDeux.IndexOf(Serre("PREV PARTIE"), StringComparison.Ordinal) >= 0
               && serreDeux.IndexOf(Serre("PREV PARTIE"), StringComparison.Ordinal) < serreDeux.IndexOf(Serre("BANC DEMANDE"), StringComparison.Ordinal),
               "TRA-014 CA01 : plusieurs instances, dans l'ordre demandé");

        // CA02 : les declarations inscrites au RCS un jour donne.
        var (sDecl, pDecl, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: "2026-12-14"));
        var serreDecl = pDecl is null ? "" : Serre(TexteDuPdf(pDecl.Pdf));
        exiger(sDecl == HttpStatusCode.OK && pDecl is { Etiquettes: 2 } && serreDecl.Contains(Serre("Inscription n° F26/000001 du 14/12/2026"))
               && serreDecl.Contains(Serre("Inscription n° F26/000002 du 14/12/2026")) && serreDecl.Contains(Serre("Immatriculation"))
               && serreDecl.Contains(Serre("Modification")) && serreDecl.Contains(Serre("BANC RCS"))
               && serreDecl.Contains(Serre("Gestion 2020B09002 — RCS 418 900 002")) && !serreDecl.Contains("F26/000099"),
               $"TRA-014 CA02 : une étiquette par inscription du jour (chrono, date, type, dénomination, gestion, SIREN), pas celles de la veille ({pDecl?.Etiquettes})");
        exiger(serreDecl.IndexOf("F26/000001", StringComparison.Ordinal) < serreDecl.IndexOf("F26/000002", StringComparison.Ordinal),
               "TRA-014 CA02 : rangées par numéro chrono");

        // CA03 : la planche -- deux etiquettes par ligne, sur autant de pages qu'il en faut.
        var (_, pPlanche, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: "2026-12-15"));
        var textePlanche = pPlanche is null ? "" : TexteDuPdf(pPlanche.Pdf);
        var toutes = Enumerable.Range(1, 25).All(n => textePlanche.Contains($"F26/0010{n:00}", StringComparison.Ordinal));
        exiger(pPlanche is { Etiquettes: 25 } && pPlanche.Pages >= 2 && Pages(pPlanche.Pdf) == pPlanche.Pages && toutes,
               $"TRA-014 CA03 : 25 étiquettes tiennent sur {pPlanche?.Pages} pages, aucune perdue");
        using (var lu = PdfDocument.Open(pPlanche?.Pdf ?? []))
        {
            var mots = lu.GetPage(1).GetWords().Where(w => w.Text.StartsWith("F26/0010", StringComparison.Ordinal)).ToList();
            var premiere = mots.FirstOrDefault(w => w.Text == "F26/001001");
            var deuxieme = mots.FirstOrDefault(w => w.Text == "F26/001002");
            exiger(premiere is not null && deuxieme is not null && Math.Abs(premiere.BoundingBox.Bottom - deuxieme.BoundingBox.Bottom) < 2
                   && deuxieme.BoundingBox.Left > premiere.BoundingBox.Left + 200,
                   "TRA-014 CA03 : deux étiquettes par ligne (la 2e à droite de la 1re, à la même hauteur)");
        }

        // CA04 : droits, rien a etiqueter, demandes mal formees -- et rien n'est ecrit.
        var (s403i, _, c403i) = await EtiquettesAsync(lecteur, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [Instance]));
        var (s403d, _, c403d) = await EtiquettesAsync(lecteur, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: "2026-12-14"));
        var (s200d, _, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: "2026-12-14"));
        exiger(s403i == HttpStatusCode.Forbidden && c403i.Contains("processus 'JREG'") && s403d == HttpStatusCode.Forbidden && c403d.Contains("processus 'RETIQ1'")
               && s200d == HttpStatusCode.OK,
               $"TRA-014 CA04 : les étiquettes d'instances exigent JREG, celles des déclarations RETIQ1 ({(int)s403i}/{(int)s403d}, avec le droit {(int)s200d})");
        var (sVide, _, cVide) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [InstanceSansPartie]));
        var (sJourVide, _, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: "2026-12-01"));
        exiger(sVide == HttpStatusCode.UnprocessableEntity && cVide.Contains("Aucun élément trouvé") && sJourVide == HttpStatusCode.UnprocessableEntity,
               $"TRA-014 CA04 : rien à étiqueter rend « Aucun élément trouvé » ({(int)sVide}/{(int)sJourVide})");
        var (sNature, _, _) = await EtiquettesAsync(http, new DemandeEtiquettes("autres", [Instance]));
        var (sSansJour, _, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations));
        var (sSansInstance, _, _) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureInstances, []));
        exiger(sNature == HttpStatusCode.BadRequest && sSansJour == HttpStatusCode.UnprocessableEntity && sSansInstance == HttpStatusCode.UnprocessableEntity,
               $"TRA-014 CA04 : nature inconnue 400, jour ou instance manquants 422 ({(int)sNature}/{(int)sSansJour}/{(int)sSansInstance})");
        exiger(await CompterAsync(b, "v2.DEMANDE_EDITION") == editionsAvant, "TRA-014 CA04 : une planche est une lecture : aucune édition écrite");
    }

    // ================================================================ SED-015 CA05 : LE COURRIER A L'HEURE DU GREFFE (lot 35)

    /// <summary>
    /// Le greffe passe au fuseau de Mayotte (UTC+3) et l'horloge du serveur a 21:30 UTC (22:30 a Paris) : a Mayotte, il est deja 00:30 le
    /// lendemain. Le courrier type, sa demande COURRIER et son edition sont dates de cette heure-la (la route lit HorlogeGreffe.MaintenantAsync) ;
    /// une route qui relirait l'horloge du serveur (DateTime.Now) ecrirait l'heure de la machine du banc, et ce controle tomberait.
    /// </summary>
    private static async Task HeureDuGreffeAsync(Action<bool, string> exiger, HttpClient http, Bases b, HorlogeBanc horloge)
    {
        Console.WriteLine("SED-015 : le courrier est daté à l'heure du greffe, pas à celle du serveur");
        await Executer(b.Commune.Connexion, HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauMayotte), ("@c", Greffe));
        horloge.Fixe = HorlogeBanc.SoireeUtc;
        var (statut, corps) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI", "Maître Paul POSTULANT",
                                                                         "3 rue du Palais\n38000 GRENOBLE"));
        horloge.Fixe = null;
        await Executer(b.Commune.Connexion, HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauParis), ("@c", Greffe));
        var r = Resultat(corps);
        var dates = r?.Editions.FirstOrDefault() is { } e ? await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(CONVERT(varchar(16), d.CreeLe, 120), '|', CONVERT(varchar(16), e.DMNED_DATE_CREATION, 120))
            FROM v2.DEMANDE_EDITION AS e JOIN rcs.DemandeLiee AS d ON d.Id = e.DMNED_ID_DMND WHERE e.DMNED_ID_DMNED = @e
            """, ("@e", e.IdEdition)) : "";
        var attendu = $"{HorlogeBanc.LendemainMayotte}|{HorlogeBanc.LendemainMayotte}";
        exiger(statut == HttpStatusCode.OK && dates == attendu,
               $"SED-015 CA05 : à 21:30 UTC, le courrier écrit pour un greffe de Mayotte (UTC+3) -- sa demande COURRIER et son édition -- est daté du " +
               $"LENDEMAIN 00:30, l'heure du greffe, ni celle du serveur, ni UTC (attendu {attendu}, lu {dates} ; {(int)statut} « {r?.Message} »)");
    }

    // ================================================================ LA BARRE « ÉCRIRE » DU PLAN DE TRAVAIL (lot 23)

    private const string NumeroRcs = "2020B09002", NumeroInstance = "2025R09001";

    /// <summary>
    /// Le transport de la session du plan de travail. La LECTURE du dossier RCS et de l'instance (leurs bancs : tests/EcransMainBaseCheck et
    /// tests/DossierReelCheck, sur des dizaines de tables de RIG v2 que la base de ce banc n'a pas) rend ce que la base du banc porte pour eux
    /// (rec.DossierRcs 3950201 et son adresse, jeu.InstanceV2 3950101) ; tout le reste va au VRAI serveur en memoire : la liste des courriers,
    /// leur ecriture, la lecture de leur document. Les EDITIONS de l'instance se lisent par la vraie lecture (LectureDossierJudiciaire.EditionsAsync).
    /// </summary>
    private sealed class TransportDuPlan(HttpMessageHandler serveur, string baseGreffe) : DelegatingHandler(serveur)
    {
        private const string Dossiers = "/ecrans-main/" + Greffe + "/dossiers/", Affaires = "/ecrans-main/" + Greffe + "/affaires/";

        /// <summary>Les planches d'etiquettes demandees au serveur (TRA-014, lot 37) : un bouton grise n'en demande aucune.</summary>
        public int Planches { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var chemin = requete.RequestUri!.AbsolutePath;
            if (chemin == RoutesCourriers.EtiquettesPour(Greffe)) Planches++;
            ElementLu[] editions = [];
            if (chemin == Affaires + NumeroInstance)
            {
                await using var cn = new SqlConnection(baseGreffe);
                await cn.OpenAsync(ct);
                editions = await RigV3.Serveur.Socle.EcransMain.LectureDossierJudiciaire.EditionsAsync(cn, "Instance", Instance, ct);
            }
            object? lu = chemin switch
            {
                Dossiers + NumeroRcs => new DossierDemande(new DossierLu(DossierRcs, NumeroRcs, "418900002", "BANC RCS", false,
                    new IdentiteDossierLue("SAS", "", "", "", "12 RUE DU BANC 38000 GRENOBLE", "", new DateTime(2020, 1, 15), null, null, new DateTime(2020, 1, 15)),
                    new RegistreLu(new GreffeLu("Greffe du Tribunal de Commerce de Grenoble", "GRENOBLE", "Place Firmin Gautier"), "B1", false), [])),
                Dossiers + NumeroInstance => new DossierDemande(null),
                Affaires + NumeroInstance => new AffaireDemandee(new AffaireJudiciaireLue(NaturesAffaire.Instance, Instance, NumeroInstance, "Instance",
                    "La SAS BANC DEMANDE # Monsieur Jean DUPONT", "", null, "", [], [], [], []) { Editions = editions }),
                _ when chemin.StartsWith(Dossiers, StringComparison.Ordinal) && chemin.EndsWith("/pieces", StringComparison.Ordinal) => new PiecesDemandees([]),
                _ => null,
            };
            return lu is null ? await base.SendAsync(requete, ct)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(lu, lu.GetType(), options: Json) };
        }
    }

    /// <summary>Les documents produits du greffe (« Documents produits », lot 12) : leur verdict de suppression et leur envoi par courriel (lot 14).</summary>
    private static async Task<DocumentsProduits?> DocumentsProduitsAsync(HttpClient http)
        => await http.GetFromJsonAsync<DocumentsProduits>(RoutesEditionsSuivi.Pour(RoutesEditionsSuivi.Liste, Greffe), Json);

    /// <summary>La demande sur laquelle l'edition <paramref name="edition"/> est posee : processus, etat, en cours, dossier RCS, affaire, indicatif,
    /// nom, validee, arrivee, numero (vide : aucune).</summary>
    private static Task<string> DemandeDeLEditionAsync(Bases b, int edition) => Valeur(b.Greffe.Connexion, """
        SELECT CONCAT(d.CodeFonction, '|', d.Etat, '|', CONVERT(int, d.EstEnCours), '|', d.IdDossier, '|', d.IdAffaire, '|',
                      d.NumeroIndicatif, '|', d.Nom, '|', CASE WHEN d.ValideeLe IS NULL THEN 'non validee' ELSE 'validee' END, '|',
                      CASE WHEN d.IdArrivee IS NULL THEN 'sans arrivee' ELSE 'arrivee' END, '|', d.NumeroDemande)
        FROM v2.DEMANDE_EDITION AS e JOIN rcs.DemandeLiee AS d ON d.Id = e.DMNED_ID_DMND WHERE e.DMNED_ID_DMNED = @e
        """, ("@e", edition));

    /// <summary>
    /// TRA-013, LOT 24 (decision du chef, regle 6 : comme RIG v2) -- LA DEMANDE COURRIER et LE CANAL du courrier. Dans RIG v2, PROC_COURRIER cree
    /// la demande COURRIER rattachee au dossier (_RattacherDemande, PROC_COURRIER.cs:128-147) et son tableau d'edition lot 2 propose le canal a la
    /// validation. Sans la demande, le courrier n'etait ni dans l'« Historique des pièces » du dossier, ni supprimable (« La suppression ne se
    /// vérifie pas ») ; sans le canal, « Envoyer par courriel » restait grise (phase-3-bilan.md § 3.2).
    /// </summary>
    private static async Task DemandeEtCanalAsync(Action<bool, string> exiger, HttpClient http, Bases b)
    {
        Console.WriteLine("TRA-013 (lot 24) : la demande COURRIER du courrier et son canal");
        const string Rcs = "12 RUE DU BANC\n38000 GRENOBLE";

        // CA08 (CONTROLE CLE du lot 24) : le courrier d'un dossier RCS est pose sur SA demande COURRIER, close, rattachee au dossier.
        var demandesAvant = await CompterAsync(b, "rcs.Demande");
        var (s8, c8) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs));
        var r8 = Resultat(c8);
        var e8 = r8?.Editions.FirstOrDefault()?.IdEdition ?? 0;
        var demande8 = await DemandeDeLEditionAsync(b, e8);
        var numero8 = demande8.Split('|').Last();
        exiger(s8 == HttpStatusCode.OK && demande8.StartsWith("COURRIER|V|0|3950201||2020B09002|BANC RCS|validee|arrivee|D", StringComparison.Ordinal)
               && await CompterAsync(b, "rcs.Demande") == demandesAvant + 1
               && r8!.Message.Contains($"demande {numero8} rattachée à 2020B09002 BANC RCS", StringComparison.Ordinal),
               $"TRA-013 CA08 (contrôle clé) : le courrier d'un dossier RCS crée la demande COURRIER, close (« V », plus en cours, validée, son arrivée), rattachée au dossier (IdDossier, n° de gestion, nom), et son édition est posée sur elle ({demande8} ; « {r8?.Message} »)");
        // L'« Historique des pièces » du dossier liste les editions des demandes du dossier (LecturePiecesDossier.RequeteEditions : IdDossier,
        // hors inscription) ; la « File des éditions » relit la demande de l'edition pour son verdict de suppression (lot 12).
        var historique = await Valeur(b.Greffe.Connexion, """
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS x
            WHERE x.DMNED_ID_DMNED = @e AND x.DMNED_ID_DMND IN (SELECT d.Id FROM rcs.DemandeLiee AS d WHERE d.IdDossier = @id AND d.IdSurete IS NULL)
            """, ("@e", e8), ("@id", DossierRcs));
        var suivi = await DocumentsProduitsAsync(http);
        var doc8 = suivi?.Documents.FirstOrDefault(d => d.IdEdition == e8);
        exiger(historique == "1" && doc8 is { MotifNonSupprimable: null } && doc8.Demande == numero8,
               $"TRA-013 CA08 : le courrier est dans les éditions des demandes du dossier (l'« Historique des pièces ») et « Documents produits » le dit supprimable, sous sa demande ({historique} ; {doc8?.Demande} ; « {doc8?.MotifNonSupprimable} »)");

        // CA11 (lot 24 du plan-9ec7f16d, 24/12/2026) : le COURRIER VIDE de RIG v2 (processus COURRIER, ECOURRIER_1), propose en tete quand le greffe a son modele -- la demande et sa ligne d'edition, un
        // destinataire sans adresse, et le document demande a la V3. Le modele est retire a la fin : les controles qui suivent n'en ont pas.
        await Valeur(b.Greffe.Connexion, """
            IF OBJECT_ID(N'v2.INFO_DESTINATAIRE') IS NULL CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY, INFDS_TRANSMISSION varchar(3) NULL, INFDS_NOM_DESTINATAIRE varchar(255) NULL, INFDS_BLOC_ADRESSE varchar(800) NULL, INFDS_CLIENT bit NULL);
            IF OBJECT_ID(N'v2.LIGNE_EDITION') IS NULL CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL, LGEDT_ID_INFDS int NULL, LGEDT_CODE_MODELE_DOC varchar(20) NULL, LGEDT_NUM_ORDRE smallint NULL, LGEDT_NOMBRE smallint NULL, LGEDT_SCEAU varchar(32) NULL, LGEDT_TRANSMISSION varchar(3) NULL,
                LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NULL, LGEDT_ETAT_TRS varchar(1) NULL, LGEDT_IMP_BAC varchar(20) NULL);
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_INFDS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_INFDS int NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_RECTO_VERSO') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_RECTO_VERSO bit NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRE_GENERATION varchar(max) NULL;
            DBCC CHECKIDENT(N'rcs.Affaire', RESEED, 3955001) WITH NO_INFOMSGS;
            INSERT INTO edi.ModeleLotUn (Code, Version, Fichier, Contenu, Empreinte, Origine) VALUES ('ECOURRIER_1_IMP', 1, 'ECOURRIER_1_IMP.docx', 0x00, CONVERT(binary(32), 0), 'banc');
            SELECT 1
            """);
        var avecVide = await ModelesAsync(http, "DOSSIER_RCS", DossierRcs);
        var (s11, c11) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", RoutesCourriers.CodeCourrierVide));
        var r11 = Resultat(c11);
        var lu11 = await Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(d.CodeFonction, '|', d.Etat, '|', d.IdDossier, '|', d.NumeroIndicatif, '|', d.Nom, '|', l.LGEDT_CODE_MODELE_DOC, '|', i.INFDS_CLIENT, '|', i.INFDS_BLOC_ADRESSE, '|', e.DMNED_CODE_MAQUETTE)
            FROM rcs.DemandeLiee AS d JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_DMND = d.Id JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.Id
            WHERE d.Id = @d
            """, ("@d", r11?.Ids.FirstOrDefault() ?? "0"));
        exiger(avecVide?.Modeles.Select(m => m.Code).SequenceEqual([RoutesCourriers.CodeCourrierVide, "COURRIER_DIV"]) == true && s11 == HttpStatusCode.OK
               && lu11 == "COURRIER|V|3950201|2020B09002|BANC RCS|ECOURRIER_1_IMP|1||ECOURRIER_1_IMP",
               $"TRA-013 CA11 : le courrier vide est proposé en tête et s'écrit sans destinataire : demande COURRIER du dossier, ligne ECOURRIER_1 et son document ({lu11} ; « {r11?.Message ?? c11} »{(s11 == HttpStatusCode.OK ? "" : " ; " + await Valeur(b.Commune.Connexion, "SELECT TOP (1) Message FROM soc.ErreurTechnique ORDER BY Id DESC"))})");
        // Lot 39 : les cases que l'agent decoche suivent la demande d'edition, d'ou le document les lit ; un code inconnu ne s'y ecrit pas.
        var (_, sansSceau) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", RoutesCourriers.CodeCourrierVide) { Sans = ["sceau", "villeDate", "autre"] });
        var retires = await Valeur(b.Greffe.Connexion, "SELECT MAX(CONVERT(nvarchar(200), DMNED_PARAMETRE_GENERATION)) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", Resultat(sansSceau)?.Ids.FirstOrDefault() ?? "0"));
        exiger(retires == "<PARAMETRES SANS=\"villeDate,sceau\" />", $"TRA-013 CA11 : le courrier vide sans la ville ni le sceau garde les cases décochées ({retires} ; {Resultat(sansSceau)?.Message ?? sansSceau})");
        await PlusieursEtRecommandeAsync(exiger, http, b);
        await Valeur(b.Greffe.Connexion, "DELETE FROM edi.ModeleLotUn WHERE Origine = 'banc'; SELECT 1");

        // CA09 : le CANAL. Les modeles de courriel du greffe sont proposes (sans ceux d'Amitel pour un autre agent) ; par courriel, les regles du
        // tableau des editions de RIG v2 (OPE_TAB_LOT3._VerifierLot2, :644-660) refusent champ par champ, rien n'est ecrit.
        var proposes = await ModelesAsync(http, "DOSSIER_RCS", DossierRcs);
        exiger(proposes?.ModelesCourriel?.Select(m => m.Type + "/" + m.Libelle).SequenceEqual(["COURRIER_RCS/Courrier du registre"]) == true,
               $"TRA-013 CA09 : la barre propose les modèles de courriel du greffe, sans celui réservé à Amitel ({string.Join(", ", proposes?.ModelesCourriel?.Select(m => m.Type) ?? [])})");
        var editionsAvant = await CompterAsync(b, "v2.DEMANDE_EDITION");
        demandesAvant = await CompterAsync(b, "rcs.Demande");
        string[] Champs(string corps) => Resultat(corps)?.Erreurs.Select(e => e.Champ + " : " + e.Message).ToArray() ?? [];
        var (sFaux, cFaux) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs,
                                                                          Canal: "courriel", Courriel: "pas une adresse"));
        var (sInconnu, cInconnu) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs,
                                                                                Canal: "courriel", Courriel: "greffe@exemple.invalid", ModeleCourriel: "INCONNU"));
        var (sVide, cVide) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs,
                                                                          Canal: "courriel", Courriel: " ; ", ModeleCourriel: "COURRIER_RCS"));
        var (sInterne, cInterne) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "FICHE_INST", Canal: "courriel",
                                                                                Courriel: "greffe@exemple.invalid", ModeleCourriel: "COURRIER_RCS"));
        var (sFax, cFax) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs, Canal: "fax"));
        exiger(sFaux == HttpStatusCode.UnprocessableEntity
               && Champs(cFaux).SequenceEqual([GesteEcran.Cle("Courrier", "Adresse du courriel") + " : " + "Le courriel (pas une adresse) n'est pas correct.",
                   GesteEcran.Cle("Courrier", "Modèle du courriel") + " : " + "L'envoi par courriel nécessite le type de message à envoyer. Le modèle de courriel  n'est pas correct."])
               && sInconnu == HttpStatusCode.UnprocessableEntity
               && Champs(cInconnu).SequenceEqual([GesteEcran.Cle("Courrier", "Modèle du courriel") + " : " + "Le modèle de courriel « INCONNU » n'existe pas dans les modèles du greffe."])
               && sVide == HttpStatusCode.UnprocessableEntity
               && Champs(cVide).SequenceEqual([GesteEcran.Cle("Courrier", "Adresse du courriel") + " : " + "L'envoi par courriel nécessite un courriel valide et le type de message à envoyer. Le courriel  n'est pas correct."])
               && sInterne == HttpStatusCode.UnprocessableEntity && Champs(cInterne).Single().StartsWith(GesteEcran.Cle("Courrier", "Canal") + " : Le courrier « Fiche Instance » va au document interne", StringComparison.Ordinal)
               && sFax == HttpStatusCode.UnprocessableEntity && Champs(cFax).Single().Contains("Canal « fax » inconnu", StringComparison.Ordinal)
               && await CompterAsync(b, "v2.DEMANDE_EDITION") == editionsAvant && await CompterAsync(b, "rcs.Demande") == demandesAvant,
               $"TRA-013 CA09 : par courriel, une adresse fausse ou vide, un modèle manquant ou inconnu, un document interne, un canal inconnu sont refusés champ par champ, aux mots de RIG v2 ; ni demande ni édition écrite ({string.Join(" / ", Champs(cFaux).Concat(Champs(cInconnu)).Concat(Champs(cVide)).Concat(Champs(cInterne)).Concat(Champs(cFax)))})");
        var (s9, c9) = await EcrireAsync(http, new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs,
                                                                    Canal: "courriel", Courriel: " greffe@exemple.invalid ; compta@exemple.invalid ;", ModeleCourriel: "COURRIER_RCS"));
        var r9 = Resultat(c9);
        var e9 = r9?.Editions.FirstOrDefault()?.IdEdition ?? 0;
        var ligne9 = await EditionAsync(b, e9);
        exiger(s9 == HttpStatusCode.OK && ligne9.GetValueOrDefault("DMNED_ENVOI_PAR_MAIL") == "True"
               && ligne9.GetValueOrDefault("DMNED_ADRESSE_MAIL_DESTINATAIRE") == "greffe@exemple.invalid;compta@exemple.invalid"
               && ligne9.GetValueOrDefault("DMNED_EMAIL_TYPE") == "COURRIER_RCS" && ligne9.GetValueOrDefault("DMNED_IMPRESSION") == "False"
               && ligne9.GetValueOrDefault("DMNED_PHASE_TRAITEMENT") == "E" && (await DemandeDeLEditionAsync(b, e9)).StartsWith("COURRIER|V|0|3950201|", StringComparison.Ordinal)
               && r9!.Message.Contains("Envoi par courriel à greffe@exemple.invalid;compta@exemple.invalid (modèle COURRIER_RCS)", StringComparison.Ordinal),
               $"TRA-013 CA09 : par courriel, l'édition porte l'envoi, les adresses nettoyées et le modèle choisi, n'est pas imprimée (« E ») et reste posée sur sa demande COURRIER ({string.Join(" ; ", ligne9.Where(kv => kv.Key is "DMNED_ENVOI_PAR_MAIL" or "DMNED_ADRESSE_MAIL_DESTINATAIRE" or "DMNED_EMAIL_TYPE" or "DMNED_IMPRESSION" or "DMNED_PHASE_TRAITEMENT").Select(kv => kv.Key + "=" + kv.Value))} ; « {r9?.Message} »)");
        suivi = await DocumentsProduitsAsync(http);
        var envoi9 = suivi?.Documents.FirstOrDefault(d => d.IdEdition == e9)?.Courriel;
        var envoi8 = suivi?.Documents.FirstOrDefault(d => d.IdEdition == e8)?.Courriel;
        exiger(envoi9 is { MotifNonEnvoyable: null } && envoi8?.MotifNonEnvoyable == MessagesEnvoiDocuments.SansModele("Courrier Divers RCS"),
               $"TRA-013 CA09 : dans « Documents produits », « Envoyer par courriel » est accepté pour le courrier écrit par courriel ; le jumeau écrit par courrier reste sans modèle, comme RIG v2 (« {envoi9?.MotifNonEnvoyable} » ; « {envoi8?.MotifNonEnvoyable} »)");

        // CA08 aussi pour une INSTANCE : la demande est rattachee a l'affaire de l'instance, son role en indicatif, sans dossier RCS.
        var (sI, cI) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", "3950101", "DEM_PROVI", "Maître Paul POSTULANT", "3 rue du Palais\n38000 GRENOBLE"));
        var demandeI = await DemandeDeLEditionAsync(b, Resultat(cI)?.Editions.FirstOrDefault()?.IdEdition ?? 0);
        exiger(sI == HttpStatusCode.OK && demandeI.StartsWith($"COURRIER|V|0||{AffaireInstance}|2025R09001|La SAS BANC DEMANDE # Monsieur Jean DUPONT|validee|", StringComparison.Ordinal),
               $"TRA-013 CA08 : le courrier d'une instance crée sa demande COURRIER close, rattachée à l'affaire de l'instance, son n° de rôle en indicatif ({demandeI})");
    }

    /// <summary>TRA-013 CA12 (lot 24 du plan-30d57fd7, 31/12/2026) : PROC_COURRIER de RIG v2 au tag 2026.6.6 -- plusieurs courriers sur une seule demande, au meme destinataire, l'imprime de La Poste avec eux,
    /// et la lettre recommandee qu'Amitel poste (mode 64, imprimee, file des recommandes du parametre) ; ses refus (PROC_COURRIER._VerifierParametrageEditions, _VerifierLrarPremium), chacun avec son jumeau accepte.</summary>
    private static async Task PlusieursEtRecommandeAsync(Action<bool, string> exiger, HttpClient http, Bases b)
    {
        await MaquetteAsync(b.Greffe.Connexion, "3801_JLRAR", MaquetteReelle("3801_JLRAR"));
        await Executer(b.Greffe.Connexion, "ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LOT_LRAR varchar(255) NULL; ALTER TABLE v2.LRAR_INFOS ADD LRARI_TYPE varchar(10) NULL;");
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_CODE_ENTITE_SOURCE, PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_LOT)
            VALUES ('JLRAR', 'Imprimé LRAR La Poste', 'FUSION_RIG', '3801_JLRAR', 'EVT_PROC', 'EDIT_LRAR', 1, 0, 'LRAR_USER');
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES
                ('LRARN', 2000, 0, N'Lettre recommandée nationale avec AR', 'LC', 4, '2C', 10, 347092931, 347399334, 1);
            IF NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = 'BEL') INSERT INTO ref.Pays (Code, Libelle) VALUES ('BEL', 'BELGIQUE');
            UPDATE ref.Pays SET Libelle = 'BELGIQUE' WHERE Code = 'BEL';
            """);
        const string Rcs = "12 RUE DU BANC\n38000 GRENOBLE";
        var courrier = new DemandeCourrier("DOSSIER_RCS", "3950201", "COURRIER_DIV", "BANC RCS", Rcs);
        Task<string> EditionsDeAsync(string corps) => Valeur(b.Greffe.Connexion, """
            SELECT CONCAT(COUNT(DISTINCT DMNED_ID_DMND), ' : ', STRING_AGG(CONCAT(DMNED_CODE_MAQUETTE, '/', DMNED_MODE_ENVOI, '/', DMNED_IMPRESSION, '/', DMNED_LOT, '/', CASE WHEN DMNED_NUM_LRAR LIKE '2C%' THEN 'n°' END), ', ') WITHIN GROUP (ORDER BY DMNED_ID_DMNED))
            FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (SELECT TRY_CONVERT(int, value) FROM STRING_SPLIT(@ids, ','))
            """, ("@ids", string.Join(",", Resultat(corps)?.Editions.Select(e => e.IdEdition) ?? [])));
        var demandes = await CompterAsync(b, "rcs.Demande");
        var (s1, c1) = await EcrireAsync(http, courrier with { Avec = [RoutesCourriers.CodeCourrierVide], Canal = RoutesCourriers.CanalLrar, Sans = ["sceau"] });
        var lu1 = await EditionsDeAsync(c1);
        exiger(s1 == HttpStatusCode.OK && lu1 == "1 : ECOURRIER_1_IMP//1//, LOT1_CDIV//1//, 3801_JLRAR/8/1/LRAR_" + Agent.ToUpperInvariant() + "/n°" && await CompterAsync(b, "rcs.Demande") == demandes + 1,
               $"TRA-013 CA12 : le courrier divers et le courrier vide cochés, en recommandé : une seule demande, les deux courriers et l'imprimé de La Poste numéroté ({lu1} ; « {Resultat(c1)?.Message ?? c1} »)");

        // Les refus ; rien n'est ecrit.
        demandes = await CompterAsync(b, "rcs.Demande");
        string Refus((HttpStatusCode Statut, string Corps) r) => r.Statut == HttpStatusCode.UnprocessableEntity ? string.Join(" / ", Resultat(r.Corps)?.Erreurs.Select(e => e.Message) ?? []) : r.Statut + " " + r.Corps;
        var etranger = Refus(await EcrireAsync(http, courrier with { Adresse = "1 GRAND PLACE\n1000 BRUXELLES\nBelgique", Canal = RoutesCourriers.CanalLrar }));
        exiger(etranger == "Impossible de générer un recommandé pour une adresse à l'étranger.", $"TRA-013 CA12 : une adresse à l'étranger est refusée en recommandé ({etranger})");
        var (sSimple, _) = await EcrireAsync(http, courrier with { Adresse = "1 GRAND PLACE\n1000 BRUXELLES\nBelgique" });
        exiger(sSimple == HttpStatusCode.OK && await CompterAsync(b, "rcs.Demande") == demandes + 1, $"TRA-013 CA12 : la même adresse passe en courrier simple, et le refus n'avait rien écrit ({sSimple})");
        var inactif = Refus(await EcrireAsync(http, courrier with { Canal = RoutesCourriers.CanalLrarAmitel }));
        exiger(inactif.Contains("MODE_ENVOI_LRAR_ACTIF", StringComparison.Ordinal) && (await ModelesAsync(http, "DOSSIER_RCS", DossierRcs))?.EnvoiAmitel == false,
               $"TRA-013 CA12 : sans le réglage du greffe, le recommandé d'Amitel n'est ni proposé ni accepté ({inactif})");
        await Executer(b.Greffe.Connexion, "INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_BOOL) VALUES ('MODE_ENVOI_LRAR_ACTIF', NULL, 1);");
        var sansFile = Refus(await EcrireAsync(http, courrier with { Canal = RoutesCourriers.CanalLrarAmitel }));
        exiger(sansFile.Contains("n'a pas de file Amitel", StringComparison.Ordinal), $"TRA-013 CA12 : sans file Amitel au paramètre d'édition, refusé ({sansFile})");
        await Executer(b.Greffe.Connexion, "UPDATE v2.PARAMETRE_EDITION SET PRMED_LOT_LRAR = 'AMILRAR', PRMED_IMPRESSION = 0 WHERE PRMED_CODE = 'COURRIER_DIV';");
        var avecVide = Refus(await EcrireAsync(http, courrier with { Canal = RoutesCourriers.CanalLrarAmitel, Avec = [RoutesCourriers.CodeCourrierVide] }));
        exiger(avecVide.Contains("« Courrier vide » n'a pas de paramètre d'édition", StringComparison.Ordinal), $"TRA-013 CA12 : le courrier vide ne part pas par Amitel ({avecVide})");
        var (sA, cA) = await EcrireAsync(http, courrier with { Canal = RoutesCourriers.CanalLrarAmitel });
        var luA = await EditionsDeAsync(cA);
        exiger(sA == HttpStatusCode.OK && luA == "1 : LOT1_CDIV/64/1/AMILRAR/" && (await ModelesAsync(http, "DOSSIER_RCS", DossierRcs))?.EnvoiAmitel == true,
               $"TRA-013 CA12 : posté par Amitel, le courrier est en mode 64, imprimé, dans la file des recommandés, sans imprimé de La Poste ({luA} ; « {Resultat(cA)?.Message ?? cA} »)");
        await Executer(b.Greffe.Connexion, "DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM = 'MODE_ENVOI_LRAR_ACTIF'; UPDATE v2.PARAMETRE_EDITION SET PRMED_LOT_LRAR = NULL, PRMED_IMPRESSION = 1 WHERE PRMED_CODE = 'COURRIER_DIV';");
    }

    /// <summary>
    /// TRA-013 depuis la BARRE « ÉCRIRE » de la page d'un dossier du greffe (Pont/PlanTravailActions.cs) : la vraie session du plan de travail,
    /// ses gestes et sa vue, comme la page les joue. Un clic sur un courrier le fait ecrire par le serveur (CourriersDuDossier.EcrireAsync), son
    /// PDF produit par le moteur commun est range dans la GED, montre dans la colonne du document et trace au journal des gestes ; un refus du
    /// serveur s'y dit, rien n'est ecrit.
    /// </summary>
    private static async Task BarreDuPlanAsync(Action<bool, string> exiger, WebApplication app, Bases b)
    {
        Console.WriteLine("TRA-013 : la barre « Écrire » du plan de travail");
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var compteAvant = Environment.GetEnvironmentVariable(ClientServeur.VariableCompte);
        // Bac a sable : JAMAIS l'etat reel de l'utilisateur (onglets, affaires recentes).
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-courriers-barre-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        var transport = new TransportDuPlan(app.GetTestServer().CreateHandler(), b.Greffe.Connexion);
        try
        {
            AffairesOuvertes.Relire();
            AffairesOuvertes.Oublier();
            SessionPlanTravail Session(string compte)
            {
                // Le compte de l'agent part dans l'en-tete de chaque appel (ClientServeur le lit a sa construction).
                Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, compte);
                var client = new ClientServeur(new Uri("http://banc-courriers/"), transport);
                var s = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
                s.Initialiser();
                return s;
            }
            static void Agir(SessionPlanTravail s, string geste, string valeur) => s.Agir(geste, JsonSerializer.SerializeToElement(valeur));
            static async Task OuvrirAsync(SessionPlanTravail s, string numero)
            {
                Agir(s, "ouvrirNumero", numero);
                await s.LectureDuDossier;
            }
            static PieceHistoriqueVue[] Historique(SessionPlanTravail s) => s.Vue().Dossier?.Historique ?? [];
            static async Task<ApercuVue?> CliquerAsync(SessionPlanTravail s, string code)
            {
                Agir(s, "actionDossier", code);
                await s.EcritureDuCourrier;
                await s.LectureDuDocument;
                return s.Vue().Dossier?.Apercu?.Apercu;
            }
            // La fenetre « Écrire » (lot 24) : un courrier a destinataire s'ecrit au geste « courrierEcrire », apres sa saisie.
            static async Task<ApercuVue?> ValiderAsync(SessionPlanTravail s)
            {
                Agir(s, "courrierEcrire", "");
                await s.EcritureDuCourrier;
                await s.LectureDuDocument;
                return s.Vue().Dossier?.Apercu?.Apercu;
            }
            static ActionDossierVue[] Ecrire(SessionPlanTravail s)
                => s.Vue().Dossier?.Actions.FirstOrDefault(v => v.Verbe == RigV3Desktop.ActionsDossier.Ecrire)?.Actions ?? [];
            static string PdfAffiche(ApercuVue? a)
                => a is { Pdf: true } && Uri.TryCreate(a.Fichier, UriKind.Absolute, out var adresse) && adresse.Host == DocumentsDuGreffe.Hote
                   && File.Exists(Path.Combine(DocumentsDuGreffe.Dossier(), Path.GetFileName(adresse.AbsolutePath)))
                    ? TexteDuPdf(File.ReadAllBytes(Path.Combine(DocumentsDuGreffe.Dossier(), Path.GetFileName(adresse.AbsolutePath)))) : "";
            async Task<string> JournalApres(string avant)
                => await Valeur(b.Greffe.Connexion, "SELECT ISNULL(STRING_AGG(Verbe, ',') WITHIN GROUP (ORDER BY Id), '') FROM soc.Journal WHERE Id > @avant AND Ecran = 'PROC_COURRIER'",
                                ("@avant", long.Parse(avant, CultureInfo.InvariantCulture)));
            async Task<string> DerniereEditionAsync(string colonnes)
                => await Valeur(b.Greffe.Connexion, $"SELECT TOP (1) CONCAT({colonnes}) FROM v2.DEMANDE_EDITION ORDER BY DMNED_ID_DMNED DESC");

            // ---- Un DOSSIER RCS du greffe : la barre propose le courrier divers COURRIER_DIV, que le serveur produit (CA06).
            var plan = Session(Agent);
            await OuvrirAsync(plan, NumeroRcs);
            var rcs = Ecrire(plan);
            exiger(rcs.FirstOrDefault(a => a.Code == "courrier:COURRIER_DIV") is { Libelle: "Courrier Divers RCS", Ecran: false, Touche: "C" }
                   && rcs.All(a => !a.Code.StartsWith("courrier:CD_", StringComparison.Ordinal)),
                   $"TRA-013 CA06 : la barre « Écrire » d'un dossier RCS du greffe propose le courrier divers que le serveur lit pour lui, aucun modèle de la démonstration ({string.Join(", ", rcs.Select(a => a.Code))})");
            var journal = await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal");
            var editions = await CompterAsync(b, "v2.DEMANDE_EDITION");
            Agir(plan, "actionDossier", "courrier:COURRIER_DIV");
            var saisie = plan.Vue().EcritureCourrier;
            exiger(saisie is { Libelle: "Courrier Divers RCS", Destinataire: "BANC RCS", Canal: "courrier", Libre: false } && saisie.Adresse.Contains("12 RUE DU BANC", StringComparison.Ordinal)
                   && saisie.ModelesCourriel.Select(m => m.Type).SequenceEqual(["COURRIER_RCS"]) && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions,
                   $"TRA-013 CA09 : un clic sur le courrier de la barre ouvre d'abord la fenêtre « Écrire » : la société et l'adresse de sa page, le canal courrier, les modèles de courriel du greffe ; rien n'est écrit avant « Écrire » ({saisie?.Destinataire} ; {saisie?.Adresse} ; {saisie?.Canal})");
            Agir(plan, "courrierEcrire", "");
            var enCours = plan.Vue().Dossier?.Apercu?.Apercu;
            await plan.EcritureDuCourrier;
            await plan.LectureDuDocument;
            var lettre = plan.Vue().Dossier?.Apercu?.Apercu;
            var texte = Serre(PdfAffiche(lettre));
            exiger(enCours is { Libelle: "Courrier Divers RCS - 2020B09002" } && (enCours.Document?.Etat is "lecture" || enCours.Pdf)
                   && lettre is { Libelle: "Courrier Divers RCS - 2020B09002", Pdf: true, Editable: false } && lettre.Message.Contains("produit pour BANC RCS", StringComparison.Ordinal)
                   && texte.Contains(Serre("BANC RCS")) && texte.Contains(Serre("418 900 002")) && texte.Contains(Serre("2020B09002"))
                   && texte.Contains(Serre("12 RUE DU BANC")) && texte.Contains(Serre("RCS GRENOBLE")) && plan.Vue().EcritureCourrier is null,
                   $"TRA-013 CA06 : « Écrire » ferme la fenêtre, ouvre la colonne du document, puis y montre le PDF produit par le serveur : dénomination, SIREN, gestion, adresse du siège ({lettre?.Message} ; {lettre?.Fichier})");
            var ligne = await DerniereEditionAsync("DMNED_CODE_ENTITE_SOURCE, '|', DMNED_VALEUR_ID_SOURCE, '|', DMNED_DESIGNATION_DESTINATAIRE, '|', DMNED_BLOC_ADRESSE_DESTINATAIRE, '|', DMNED_PHASE_TRAITEMENT");
            var rangee = await Valeur(b.Greffe.Connexion, """
                SELECT COUNT(*) FROM v2.GED_RIG AS g JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_NUM_DOCUMENT_EDITION = g.GDRG_NUM_DOCUMENT
                WHERE e.DMNED_ID_DMNED = (SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION)
                """);
            var verbes = await JournalApres(journal);
            exiger(await CompterAsync(b, "v2.DEMANDE_EDITION") == editions + 1 && ligne == "DOSSIER_RCS|3950201|BANC RCS|12 RUE DU BANC 38000 GRENOBLE|P"
                   && rangee == "1" && verbes == "a cree,a cree,a modifie",
                   $"TRA-013 CA03 : depuis la barre, une édition du dossier RCS au destinataire de sa fiche, son PDF rangé dans la GED, le geste au journal ({ligne} ; GED {rangee} ; journal {verbes})");
            var demandeBarre = await Valeur(b.Greffe.Connexion, """
                SELECT CONCAT(d.CodeFonction, '|', d.Etat, '|', d.IdDossier) FROM rcs.DemandeLiee AS d
                WHERE d.Id = (SELECT DMNED_ID_DMND FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = (SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION))
                """);
            exiger(demandeBarre == "COURRIER|V|3950201",
                   $"TRA-013 CA08 : depuis la barre aussi, le courrier est posé sur la demande COURRIER close du dossier ({demandeBarre})");

            // ---- Le CANAL COURRIEL choisi dans la fenetre (CA09) : l'edition part avec son adresse et son modele.
            Agir(plan, "actionDossier", "courrier:COURRIER_DIV");
            Agir(plan, "courrierCanal", "courriel");
            Agir(plan, "courrierCourriel", "greffe@exemple.invalid");
            Agir(plan, "courrierModeleCourriel", "COURRIER_RCS");
            var parCourriel = plan.Vue().EcritureCourrier;
            var lettreCourriel = await ValiderAsync(plan);
            var ligneCourriel = await DerniereEditionAsync("DMNED_ENVOI_PAR_MAIL, '|', DMNED_ADRESSE_MAIL_DESTINATAIRE, '|', DMNED_EMAIL_TYPE, '|', DMNED_PHASE_TRAITEMENT");
            exiger(parCourriel is { Canal: "courriel", Courriel: "greffe@exemple.invalid", ModeleCourriel: "COURRIER_RCS" } && lettreCourriel is { Pdf: true }
                   && lettreCourriel.Message.Contains("Envoi par courriel à greffe@exemple.invalid (modèle COURRIER_RCS)", StringComparison.Ordinal)
                   && ligneCourriel == "1|greffe@exemple.invalid|COURRIER_RCS|E",
                   $"TRA-013 CA09 : le canal courriel choisi dans la fenêtre « Écrire » est posé sur l'édition : envoi, adresse, modèle, non imprimée ({ligneCourriel} ; « {lettreCourriel?.Message} »)");

            // ---- Une INSTANCE du greffe : « Écrire » propose ses courriers, ceux de son type, par libellé ; ceux que la V3 ne produit pas le disent.
            await OuvrirAsync(plan, NumeroInstance);
            var inst = Ecrire(plan);
            string[] autres = [.. plan.Vue().Dossier?.Actions.Where(v => v.Verbe != RigV3Desktop.ActionsDossier.Ecrire).SelectMany(v => v.Actions).Select(a => a.Code) ?? []];
            // Puis, depuis le lot 37 (TRA-014 CA05), ses étiquettes ; puis, depuis conv-3132, les actions du tribunal, qu'elle n'avait pas.
            exiger(inst.Select(a => a.Code).SequenceEqual(["courrier:COU_LIBRE", "courrier:DEM_PROVI", "courrier:CRYSTAL", "courrier:FICHE_INST", "courrier:ABSENT",
                                                           "courrier:SANSDOCX", "courrier:SANSPARAM", RigV3Desktop.ActionsDossier.EtiquettesInstance, "redaction", "envoyerDossier"])
                   && autres.Contains("depotsJudiciaires") && autres.Contains("consultationJudiciaire") && !autres.Contains("kbis") && !autres.Contains("demandes")
                   && inst.Single(a => a.Code == "courrier:CRYSTAL").Detail.Contains("FUSION_CRYSTAL", StringComparison.Ordinal)
                   && inst.Single(a => a.Code == "courrier:FICHE_INST").Detail.StartsWith("Écrit ce courrier", StringComparison.Ordinal),
                   $"TRA-013 CA01 : la barre d'une instance du greffe propose ses modèles actifs, rangés par libellé, puis ses étiquettes, puis les actions du tribunal ; un modèle non produit le dit dans son infobulle ({string.Join(", ", inst.Select(a => a.Code))} ; {string.Join(", ", autres)})");
            journal = await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal");
            var avantLaFiche = Historique(plan);
            var fiche = await CliquerAsync(plan, "courrier:FICHE_INST");
            var texteFiche = Serre(PdfAffiche(fiche));
            var ligneFiche = await DerniereEditionAsync("DMNED_CODE_ENTITE_SOURCE, '|', DMNED_VALEUR_ID_SOURCE, '|', DMNED_DESIGNATION_DESTINATAIRE, '|', DMNED_PHASE_TRAITEMENT");
            var verbesFiche = await JournalApres(journal);
            exiger(fiche is { Libelle: "Fiche Instance - 2025R09001", Pdf: true } && texteFiche.Contains(Serre("2025R09001")) && !texteFiche.Contains(Serre("Document interne"))
                   && ligneFiche == "INSTANCE|3950101|Document interne|E" && verbesFiche == "a cree,a cree,a modifie",
                   $"TRA-013 CA03 (contrôle clé) : un clic sur « Fiche Instance » : son PDF (document interne) dans la colonne du document, l'édition de l'instance, le geste au journal ({fiche?.Message} ; {ligneFiche} ; journal {verbesFiche})");

            // L'« Historique des pièces » d'une instance (conv-3072, 23/12/2026) : sa demande COURRIER lui est rattachee comme dans RIG v2 (rcs.DemandeObjet : Instance, et Procedure sa
            // procedure collective) ; la page, relue apres l'ecriture, montre le courrier sans la rouvrir, et il s'ouvre depuis l'historique.
            var liensFiche = await Valeur(b.Greffe.Connexion, """
                SELECT STRING_AGG(CONCAT(l.Nature, '=', l.Valeur), ',') WITHIN GROUP (ORDER BY l.Nature) FROM jeu.DemandeObjet AS l
                WHERE l.IdDemande = (SELECT DMNED_ID_DMND FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = (SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION))
                """);
            var apresLaFiche = Historique(plan);
            var neuve = apresLaFiche.FirstOrDefault(p => !avantLaFiche.Any(a => a.Libelle == p.Libelle && a.Origine == p.Origine));
            if (neuve is not null) Agir(plan, "historiqueOuvrir", neuve.Id);
            await plan.LectureDuDocument;
            var rouverteFiche = plan.Vue().Dossier?.Apercu?.Apercu;
            exiger(liensFiche == $"Instance={Instance},Procedure={ProcedureDeLInstance}" && apresLaFiche.Length == avantLaFiche.Length + 1
                   && neuve is { Libelle: "Fiche Instance" } && Serre(PdfAffiche(rouverteFiche)).Contains(Serre(NumeroInstance)),
                   $"TRA-013 CA08 : le courrier d'une instance rejoint son « Historique des pièces » sans rouvrir la page, et s'y ouvre ({avantLaFiche.Length} puis {apresLaFiche.Length} pièces ; « {neuve?.Libelle} », {neuve?.Origine} ; liens {liensFiche})");

            // ---- Les REFUS du serveur se disent dans la colonne du document ; rien n'est ecrit.
            editions = await CompterAsync(b, "v2.DEMANDE_EDITION");
            Agir(plan, "actionDossier", "courrier:DEM_PROVI");
            var saisieInstance = plan.Vue().EcritureCourrier;
            var sansDest = await ValiderAsync(plan);
            var crystal = await CliquerAsync(plan, "courrier:CRYSTAL");
            exiger(sansDest is { Libelle: "Demande de Provision - 2025R09001", Pdf: false, Document: { Etat: "absent", Titre: "Courrier non écrit" } }
                   && sansDest.Message.Contains("exige un destinataire", StringComparison.Ordinal) && sansDest.Message.Contains("adresse du destinataire est obligatoire", StringComparison.Ordinal)
                   && crystal is { Document.Etat: "absent" } && crystal.Message.Contains("FUSION_CRYSTAL", StringComparison.Ordinal)
                   && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions && saisieInstance is { Destinataire: "", Adresse: "" },
                   $"TRA-013 CA05, CA02 : depuis la barre, un modèle qui exige un destinataire écrit sans lui, ou que la V3 ne produit pas, est refusé par le serveur, qui le dit ; rien n'est écrit (« {sansDest?.Message} » ; « {crystal?.Message} »)");

            // CA10 : une INSTANCE -- le destinataire se CHOISIT dans la fenetre (RIG v2 le fait choisir) ; « Demande de Provision » s'ecrit alors,
            // a ce destinataire, sur la demande COURRIER rattachee a l'affaire de l'instance. La saisie refusee est rouverte telle quelle.
            Agir(plan, "actionDossier", "courrier:DEM_PROVI");
            var rouverte = plan.Vue().EcritureCourrier;
            Agir(plan, "courrierDestinataire", "Maître Paul POSTULANT");
            Agir(plan, "courrierAdresse", "3 rue du Palais\n38000 GRENOBLE");
            var provision = await ValiderAsync(plan);
            var texteProvision = Serre(PdfAffiche(provision));
            var ligneProvision = await DerniereEditionAsync("DMNED_DESIGNATION_DESTINATAIRE, '|', DMNED_BLOC_ADRESSE_DESTINATAIRE");
            var demandeProvision = await Valeur(b.Greffe.Connexion, """
                SELECT CONCAT(d.CodeFonction, '|', d.IdAffaire, '|', d.NumeroIndicatif) FROM rcs.DemandeLiee AS d
                WHERE d.Id = (SELECT DMNED_ID_DMND FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = (SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION))
                """);
            exiger(rouverte is { Libelle: "Demande de Provision" } && provision is { Pdf: true } && texteProvision.Contains(Serre("Maître Paul POSTULANT"))
                   && texteProvision.Contains(Serre("3 rue du Palais")) && texteProvision.Contains(Serre("DEMANDE DE PROVISION"))
                   && ligneProvision == "Maître Paul POSTULANT|3 rue du Palais|38000 GRENOBLE" && demandeProvision == $"COURRIER|{AffaireInstance}|2025R09001"
                   && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions + 1,
                   $"TRA-013 CA10 : depuis la page d'une instance, « Demande de Provision » s'écrit au destinataire choisi dans la fenêtre « Écrire » : PDF à son nom et adresse, demande COURRIER rattachée à l'affaire de l'instance ({ligneProvision} ; {demandeProvision} ; « {provision?.Message} »)");
            editions = await CompterAsync(b, "v2.DEMANDE_EDITION");
            var lecteur = Session(Lecteur);
            await OuvrirAsync(lecteur, NumeroInstance);
            var interdit = await CliquerAsync(lecteur, "courrier:FICHE_INST");
            exiger(interdit is { Pdf: false, Document.Etat: "absent" } && interdit.Message.Contains("processus 'COURRIER_D'", StringComparison.Ordinal)
                   && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions,
                   $"TRA-013 CA07 : sans la fonction COURRIER_D de RIG v2, le clic est refusé avec le message de RIG v2 ; rien n'est écrit (« {interdit?.Message} »)");

            // ================= TRA-014 depuis l'interface (lot 37) : les étiquettes d'une instance depuis sa page, celles des déclarations d'un jour.
            Console.WriteLine("TRA-014 : les étiquettes depuis l'interface (barre d'une instance, écran des déclarations)");
            const string Jreg = "Vous n'êtes pas autorisé à exécuter le processus 'JREG'.", Retiq1 = "Vous n'êtes pas autorisé à exécuter le processus 'RETIQ1'.";
            static async Task<ApercuVue?> EtiquettesAsync(SessionPlanTravail s)
            {
                Agir(s, "actionDossier", RigV3Desktop.ActionsDossier.EtiquettesInstance);
                await s.EditionDesEtiquettes;
                return s.Vue().Dossier?.Apercu?.Apercu;
            }

            // CA05 (CONTROLE CLE) : depuis la page d'une instance, « Étiquettes des parties » (barre « Écrire », après ses courriers) ; un clic fait
            // produire la planche par la route des étiquettes et la colonne du document montre son PDF -- une étiquette par partie, rien d'écrit.
            journal = await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal");
            editions = await CompterAsync(b, "v2.DEMANDE_EDITION");
            await OuvrirAsync(plan, NumeroInstance);
            var barreInstance = Ecrire(plan);
            var bouton = barreInstance.FirstOrDefault(a => a.Code == RigV3Desktop.ActionsDossier.EtiquettesInstance);
            var planchesAvant = transport.Planches;
            var planche = await EtiquettesAsync(plan);
            var textePlanche = Serre(PdfAffiche(planche));
            exiger(bouton is { Libelle: "Étiquettes des parties", Ecran: false, Refus: null } && barreInstance.First(a => !a.Code.StartsWith("courrier:", StringComparison.Ordinal)) == bouton
                   && bouton.Touche is { Length: 1 } toucheEtiquettes && barreInstance.Count(a => a.Touche == toucheEtiquettes) == 1
                   && planche is { Libelle: "Étiquettes des parties - 2025R09001", Pdf: true } && transport.Planches == planchesAvant + 1
                   && textePlanche.Contains(Serre("Rôle n° 2025R09001")) && textePlanche.Contains(Serre("SAS BANC DEMANDE"))
                   && textePlanche.Contains(Serre("MR Jean DUPONT")) && textePlanche.Contains(Serre("Postulant : ME Paul POSTULANT"))
                   && !textePlanche.Contains(Serre("SANS MODE")) && planche.Message.StartsWith("2 étiquettes sur 1 page(s) pour l'instance 2025R09001", StringComparison.Ordinal)
                   && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions && await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal") == journal,
                   $"TRA-014 CA05 (contrôle clé) : depuis la page d'une instance, « Étiquettes des parties » (barre « Écrire », touche {bouton?.Touche}) produit la planche par la route "
                   + $"des étiquettes ; la colonne du document montre son PDF, une étiquette par partie ; rien d'écrit (« {planche?.Message} » ; {planche?.Fichier})");

            // CA06 : sans la fonction JREG, le bouton est grisé avec le motif du serveur, avant tout clic ; le clic le dit sans rien demander. Jumeau :
            // l'agent qui a JREG a le bouton actif (ci-dessus, Refus null).
            var sansJreg = Session(Lecteur);
            await OuvrirAsync(sansJreg, NumeroInstance);
            var grise = Ecrire(sansJreg).FirstOrDefault(a => a.Code == RigV3Desktop.ActionsDossier.EtiquettesInstance);
            planchesAvant = transport.Planches;
            var refusee = await EtiquettesAsync(sansJreg);
            exiger(grise is { Refus: Jreg } && refusee is { Pdf: false, Document: { Etat: "absent", Titre: "Étiquettes non éditées" } } && refusee.Message == Jreg
                   && transport.Planches == planchesAvant,
                   $"TRA-014 CA06 : sans la fonction JREG de RIG v2, « Étiquettes des parties » est grisée avec le motif du serveur (« {grise?.Refus} ») ; le clic le dit, "
                   + $"sans rien demander au serveur ({transport.Planches - planchesAvant} appel)");

            // CA06 : le droit retiré entre l'ouverture et le clic -- le serveur refuse (403) : la colonne du document dit son motif, le bouton se grise avec lui.
            await Executer(b.Greffe.Connexion, "DELETE FROM soc.RoleFonction WHERE Role = 'BANC_COURRIERS' AND Fonction = 'JREG';");
            try
            {
                var retire = await EtiquettesAsync(plan);
                var apres = Ecrire(plan).FirstOrDefault(a => a.Code == RigV3Desktop.ActionsDossier.EtiquettesInstance);
                exiger(retire is { Pdf: false, Document.Etat: "absent" } && retire.Message.Contains("processus 'JREG'", StringComparison.Ordinal)
                       && apres?.Refus?.Contains("processus 'JREG'", StringComparison.Ordinal) == true,
                       $"TRA-014 CA06 : refusé au clic par le serveur (403), le motif du serveur est affiché dans la colonne du document et grise le bouton (« {retire?.Message} »)");
            }
            finally
            {
                await Executer(b.Greffe.Connexion, "INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_COURRIERS', 'JREG');");
            }

            // CA07 : l'écran « Étiquettes des déclarations » (PROC_RETIQ1, menu « Registres et parutions », comme RETIQ1 au menu RCS de RIG v2) -- le jour, puis la
            // planche du serveur ; un jour sans inscription : « Aucun élément trouvé » ; sans RETIQ1, le bouton grisé avec le motif du serveur.
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
            var pontAgent = new ClientServeur(new Uri("http://banc-courriers/"), transport);
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Lecteur);
            var pontLecteur = new ClientServeur(new Uri("http://banc-courriers/"), transport);
            var ecran = await EcranEtiquettes.LireAsync(pontAgent, Greffe);
            var ecranLecteur = await EcranEtiquettes.LireAsync(pontLecteur, Greffe);
            var declarations = await EcranEtiquettes.EditerAsync(pontAgent, Greffe, "2026-12-14");
            var texteDeclarations = declarations.Planche is { } pd ? Serre(TexteDuPdf(pd.Pdf)) : "";
            var jourVide = await EcranEtiquettes.EditerAsync(pontAgent, Greffe, "2026-12-01");
            var declarationsLecteur = await EcranEtiquettes.EditerAsync(pontLecteur, Greffe, "2026-12-14");
            exiger(ecran is { Mode: EcranEtiquettes.Serveur, Refus: null } && ecran.Jour == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   && declarations is { Mode: EcranEtiquettes.Serveur, Planche: { Etiquettes: 2, Pages: 1 } }
                   && texteDeclarations.Contains(Serre("Inscription n° F26/000001 du 14/12/2026")) && texteDeclarations.Contains(Serre("Gestion 2020B09002 — RCS 418 900 002"))
                   && MenuAccueil.EntreeDe("Registres et parutions", EcranEtiquettes.Code) is { Libelle: "Étiquettes des déclarations" }
                   && CatalogueEcrans.Nom(EcranEtiquettes.Code) == EcranEtiquettes.NomEcran,
                   $"TRA-014 CA07 : l'écran « Étiquettes des déclarations » du menu propose le jour même et édite par le pont la planche du jour choisi : 2 étiquettes, "
                   + $"chrono, date, gestion, SIREN ({declarations.Mode} « {declarations.Message} »)");
            exiger(jourVide is { Mode: EcranEtiquettes.Rejete, Planche: null } && jourVide.Message?.Contains("Aucun élément trouvé", StringComparison.Ordinal) == true
                   && ecranLecteur is { Mode: EcranEtiquettes.Serveur, Refus: Retiq1 } && declarationsLecteur is { Mode: EcranEtiquettes.Refuse, Planche: null }
                   && declarationsLecteur.Message?.Contains("processus 'RETIQ1'", StringComparison.Ordinal) == true
                   && await CompterAsync(b, "v2.DEMANDE_EDITION") == editions && await Valeur(b.Greffe.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal") == journal,
                   $"TRA-014 CA07 : un jour sans inscription rend « Aucun élément trouvé » ; sans RETIQ1, l'écran grise le bouton avec le motif du serveur et le refus "
                   + $"403 est rendu tel quel (« {ecranLecteur.Refus} » ; « {declarationsLecteur.Message} ») ; rien d'écrit");
        }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, compteAvant);
            try { File.Delete(etat); } catch (IOException) { }
        }
    }

    // ================================================================ LA COPIE DE DEV

    /// <summary>
    /// Un courrier type et deux planches depuis la COPIE DE DEV : ses lignes (parametres, modeles, maquettes et leur .docx, l'instance, ses
    /// parties et mandataires, les inscriptions du jour et leurs dossiers) sont LUES en SELECT seul puis recopiees dans une base jetable, ou les
    /// routes produisent les documents ; chaque PDF est ecrit dans <paramref name="dossier"/> et relu.
    /// </summary>
    internal static async Task CopieDevAsync(Action<bool, string> exiger, string dossier, int idInstance, string jour)
    {
        var reglages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(reglages));
        var baseV3 = json.RootElement.GetProperty("baseV3").GetString()!;
        var greffeDev = json.RootElement.GetProperty("greffe").GetString()!;
        var source = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = baseV3, ApplicationIntent = ApplicationIntent.ReadOnly };
        Console.WriteLine($"Copie de dev : {source.DataSource} / {baseV3} (lecture seule), greffe {greffeDev}, instance {idInstance}, jour {jour}");

        await using var b = await PreparerAsync();
        await using var dev = new SqlConnection(source.ConnectionString);
        await dev.OpenAsync();
        async Task Copier(string select, string table, params (string Nom, object Valeur)[] p)
        {
            await using var cmd = new SqlCommand(select, dev);
            foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
            await using var r = await cmd.ExecuteReaderAsync();
            await using var cible = new SqlConnection(b.Greffe.Connexion);
            await cible.OpenAsync();
            using var copie = new SqlBulkCopy(cible, SqlBulkCopyOptions.KeepIdentity, null) { DestinationTableName = table };
            for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
            await copie.WriteToServerAsync(r);
        }
        await Executer(b.Greffe.Connexion, "DELETE FROM v2.PARAM_EDITIONS; DELETE FROM v2.CODE_GREFFE; DELETE FROM v2.TYPE_GREFFE;");
        await Copier("SELECT TOP (1) * FROM v2.PARAM_EDITIONS", "v2.PARAM_EDITIONS");
        await Copier("SELECT @g AS R_CODEGREFFE_VALEUR, R_CODEGREFFE_TYPE_GREFFE, R_CODEGREFFE_DEVELOPPE_EDIT FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @dev",
                     "v2.CODE_GREFFE", ("@g", Greffe), ("@dev", greffeDev));
        await Copier("SELECT R_TYPEGREFFE_VALEUR, R_TYPEGREFFE_NOM_GREFFE_MIN, R_TYPEGREFFE_NOM_GREFFE_MAJ, R_TYPEGREFFE_NOM_TRIBUNAL_MIN, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ FROM v2.TYPE_GREFFE", "v2.TYPE_GREFFE");
        await Copier("SELECT Code, Libelle, ParametreEdition, AvecDestinataire, EstActif, TypeEntite FROM edi.CourrierJudiciaire", "edi.CourrierJudiciaire");
        await Copier("""
            SELECT PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_CODE_ENTITE_SOURCE,
                   PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_LOT
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE IN (SELECT ParametreEdition FROM edi.CourrierJudiciaire) OR PRMED_CODE = 'COURRIER_DIV'
            """, "v2.PARAMETRE_EDITION");
        const string Maquettes = "SELECT PRMED_CODE_MAQUETTE FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE IN (SELECT ParametreEdition FROM edi.CourrierJudiciaire)";
        await Copier($"SELECT MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE IN ({Maquettes})", "v2.MAQUETTE");
        await Copier($"""
            SELECT g.GDRG_NUM_DOCUMENT, g.GDRG_EXTENSION, g.GDRG_FICHIER, g.GDRG_NOM_FICHIER, g.GDRG_REFERENCE, g.GDRG_LOGIN_NT_ARCHIVAGE, g.GDRG_DATE_ARCHIVAGE
            FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT IN (SELECT MQTT_NUM_DOCUMENT_DOCX FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE IN ({Maquettes}))
            """, "v2.GED_RIG");
        await Copier("SELECT INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_ENROLEMENT, INSTN_NUM_REP_GENERAL, INSTN_ID_PREVE FROM jeu.InstanceV2 WHERE INSTN_ID_INSTN = @i",
                     "jeu.InstanceV2", ("@i", idInstance));
        await Copier("""
            SELECT PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_MODE_PRESENTATION
            FROM jeu.PartieNommeeV2 WHERE PRT_ID_INSTN = @i
            """, "jeu.PartieNommeeV2", ("@i", idInstance));
        await Copier("""
            SELECT MNDTR_ID_MNDTR, MNDTR_CIVILITE, MNDTR_NOM FROM jeu.AvocatNommeV2
            WHERE MNDTR_ID_MNDTR IN (SELECT PRT_ID_MNDTR_POS FROM jeu.PartieNommeeV2 WHERE PRT_ID_INSTN = @i UNION SELECT PRT_ID_MNDTR_PLAI FROM jeu.PartieNommeeV2 WHERE PRT_ID_INSTN = @i)
            """, "jeu.AvocatNommeV2", ("@i", idInstance));
        await Copier("SELECT Code, LibelleDeveloppe FROM pcol.ModePresentation", "pcol.ModePresentation");
        await Copier("SELECT Code, LibelleEdition FROM rcs.TypeInscriptionRegistre", "rcs.TypeInscriptionRegistre");
        const string DuJour = "FROM rcs.InscriptionRegistre WHERE DateFormalite >= @j AND DateFormalite < DATEADD(day, 1, @j)";
        var j = DateTime.ParseExact(jour, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        await Copier($"SELECT Id, NumeroChrono, TypeInscription, DateFormalite {DuJour}", "rcs.InscriptionRegistre", ("@j", j));
        const string Actions = $"SELECT IdDossier FROM rcs.Action WHERE IdInscriptionRegistre IN (SELECT Id {DuJour})";
        await Copier($"SELECT a.* FROM rcs.Adresse AS a WHERE a.Id IN (SELECT e.IdAdresse FROM rcs.Identite AS e JOIN rcs.Dossier AS d ON d.IdIdentite = e.Id WHERE d.Id IN ({Actions}))",
                     "rcs.Adresse", ("@j", j));
        await Copier($"SELECT p.* FROM rcs.Personne AS p WHERE p.Id IN (SELECT e.IdPersonne FROM rcs.Identite AS e JOIN rcs.Dossier AS d ON d.IdIdentite = e.Id WHERE d.Id IN ({Actions}))",
                     "rcs.Personne", ("@j", j));
        await Copier($"SELECT e.* FROM rcs.Identite AS e WHERE e.Id IN (SELECT d.IdIdentite FROM rcs.Dossier AS d WHERE d.Id IN ({Actions}))", "rcs.Identite", ("@j", j));
        await Copier($"SELECT d.* FROM rcs.Dossier AS d WHERE d.Id IN ({Actions})", "rcs.Dossier", ("@j", j));
        await Copier($"SELECT a.* FROM rcs.Action AS a WHERE a.IdInscriptionRegistre IN (SELECT Id {DuJour})", "rcs.Action", ("@j", j));
        var instance = await Valeur(b.Greffe.Connexion, "SELECT INSTN_NUM_ROLE + ' ' + INSTN_NOM_COURANT FROM jeu.InstanceV2");
        exiger(instance.Length > 0, $"copie de dev : l'instance {idInstance} est lue ({instance})");

        await using var app = await ServeurAsync(b);
        var http = Client(app, Agent);
        Directory.CreateDirectory(dossier);
        var liste = await ModelesAsync(http, "INSTANCE", idInstance);
        Console.WriteLine("Courriers proposés pour l'instance : " + string.Join(" ; ", liste?.Modeles.Select(m => $"{m.Code} « {m.Libelle} »{(m.NonProduit is null ? "" : " NON PRODUIT : " + m.NonProduit)}") ?? []));
        exiger(liste?.Modeles.Any(m => m.Code == "DEM_PROVI" && m.NonProduit is null) == true, "copie de dev : « Demande de Provision » est proposée et produisible");

        // Le destinataire : le postulant de la premiere partie qui en a un, comme RIG v2 le propose dans la liste des destinataires.
        var postulant = await Valeur(b.Greffe.Connexion, """
            SELECT TOP (1) LTRIM(ISNULL(m.MNDTR_CIVILITE, '') + ' ' + ISNULL(m.MNDTR_NOM, '')) FROM jeu.PartieNommeeV2 AS p JOIN jeu.AvocatNommeV2 AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS
            ORDER BY p.PRT_NUM_ORDRE
            """);
        var (sType, cType) = await EcrireAsync(http, new DemandeCourrier("INSTANCE", idInstance.ToString(CultureInfo.InvariantCulture), "DEM_PROVI",
                                                                          postulant.Length > 0 ? postulant : "Maître DESTINATAIRE", "Palais de Justice\n38000 GRENOBLE"));
        var rType = Resultat(cType);
        exiger(sType == HttpStatusCode.OK && rType?.Editions.FirstOrDefault() is { Produite: true },
               $"copie de dev : le courrier type est écrit et produit ({(int)sType} « {rType?.Message} » {cType[..Math.Min(200, cType.Length)]})");
        if (rType?.Editions.FirstOrDefault() is { } e && await DocumentAsync(http, e.IdEdition) is { } pdf)
            await Ecrire("courrier-type-demande-de-provision.pdf", pdf, ["DEMANDE DE PROVISION", instance.Split(' ')[0]]);

        var (sInst, pInst, cInst) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureInstances, [idInstance]));
        exiger(sInst == HttpStatusCode.OK && pInst is { Etiquettes: > 0 }, $"copie de dev : la planche des étiquettes de l'instance est produite ({(int)sInst} {cInst[..Math.Min(120, cInst.Length)]})");
        if (pInst is not null) await Ecrire("etiquettes-instance.pdf", pInst.Pdf, ["Rôle n° " + instance.Split(' ')[0]]);

        var (sDecl, pDecl, cDecl) = await EtiquettesAsync(http, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: jour));
        exiger(sDecl == HttpStatusCode.OK && pDecl is { Etiquettes: > 0 }, $"copie de dev : la planche des étiquettes des déclarations du {jour} est produite ({(int)sDecl} {cDecl[..Math.Min(120, cDecl.Length)]})");
        if (pDecl is not null) await Ecrire("etiquettes-declarations.pdf", pDecl.Pdf, ["Inscription n°"]);

        async Task Ecrire(string nom, byte[] contenu, string[] attendus)
        {
            var chemin = Path.Combine(Path.GetFullPath(dossier), nom);
            await File.WriteAllBytesAsync(chemin, contenu);
            using var lu = PdfDocument.Open(contenu);
            Console.WriteLine($"PDF écrit : {chemin} ({contenu.Length} octets, {lu.NumberOfPages} page(s)) ; son texte :");
            foreach (var page in lu.GetPages()) Console.WriteLine("  | " + Texte(page));
            var texte = Serre(string.Join(" ", lu.GetPages().Select(Texte)));
            exiger(attendus.All(a => texte.Contains(Serre(a))), $"copie de dev : {nom} relu par PdfPig porte {string.Join(", ", attendus.Select(a => "« " + a + " »"))}");
        }
    }
}
