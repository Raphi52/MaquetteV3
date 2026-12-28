using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EditionsMoteurCheck;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;
using static EditionsMoteurCheck.MaquetteBanc;

// ============================================================ LE BANC DU MOTEUR COMMUN DES DOCUMENTS (lot 1 du plan-78e3a1ea, 18/12/2026)
// SED-001 (produire chaque document du greffe par un moteur commun, a partir de ses modeles) et SED-002 (choisir a la validation les
// documents a produire, leurs destinataires et leur canal), R\carnet\socle-editions.json. Un controle par critere, qui cite son id ; la
// numerotation des criteres est celle du compte rendu du lot (le carnet n'etait pas sur ce poste) : a recaler sur le carnet.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si le moteur etait faux :
//   - la vraie maquette 3801_CERT_FAILLITE et une procedure collective sans flux : sans l'extracteur PROC_COLL ou sans la fusion des regions
//     ETAPE / OPERATION, le certificat sort sans le nom de l'affaire, son numero, son SIREN, ses dates ;
//   - la lettre du banc : une region repetee trois fois, une ligne de tableau repetee deux fois, une region sans donnee (son texte ne doit pas
//     sortir), une operation orpheline, une valeur sur deux lignes, un champ inconnu (vide), deux pages (en-tete de premiere page puis des
//     suivantes, pied « Page n / N »), une image ;
//   - six editions qui ne se produisent pas (maquette absente, entite sans donnees, etat Crystal, en cours, deja produite, emise) : produites
//     a tort, ou bloquant les autres ;
//   - l'agent sans POOL_EDIT : produirait sans droit ;
//   - une edition non choisie (E11 avant le pont) : produite a tort ; une edition « IT » en cours ou « P » deja produite donnee au pont ;
//   - le tribunal du greffe que v2.TYPE_GREFFE et v2.CODE_GREFFE disent « perime » apres l'import, quand ref.TypeGreffe et ref.Greffe
//     (modele cible REF-002) disent le vrai : un document qui lirait encore la V2 sortirait « Tribunal perime de la V2 » (lot 34).
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 930 000 et plus.
// « EditionsMoteurCheck.exe --copie-dev <fichier.pdf> [maquette] [id PC] » : en plus, le PDF d'une affaire de la COPIE DE DEV
// (%LOCALAPPDATA%\RigV3\donnees-dev.json, lue en SELECT seul), produit par la meme route sur une base jetable.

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
        await Banc.CopieDevAsync(Exiger, args.ElementAtOrDefault(copieDev + 1) ?? Path.Combine(Path.GetTempPath(), "edition-copie-dev.pdf"),
                                 args.ElementAtOrDefault(copieDev + 2) ?? "3801_CERT_FAILLITE",
                                 int.Parse(args.ElementAtOrDefault(copieDev + 3) ?? "27791", CultureInfo.InvariantCulture));
    else await Banc.JouerAsync(Exiger);
}
catch (Exception e)
{
    echecs.Add("exception : " + e);
    Console.WriteLine(e);
}
Console.WriteLine();
Console.WriteLine($"EditionsMoteurCheck : {reussis} controle(s) passe(s), {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9381", Agent = "banc.editions", Lecteur = "banc.lecteur";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Aujourdhui = DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Le texte d'une page lue par PdfPig : ses mots, separes d'un blanc.</summary>
    private static string Texte(UglyToad.PdfPig.Content.Page page) => string.Join(" ", page.GetWords().Select(w => w.Text));

    /// <summary>Sans blancs, pour comparer un texte a celui d'un PDF (les mots y sont poses un a un).</summary>
    private static string Serre(string s) => Regex.Replace(s, @"\s+", "");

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

    /// <summary>Le fichier rangé dans GED_RIG comme RIG v2 : une archive ZIP du fichier.</summary>
    private static byte[] Zip(string nom, byte[] contenu)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var e = z.CreateEntry(nom).Open()) e.Write(contenu);
        return m.ToArray();
    }

    /// <summary>Les deux bases (commune, greffe), le greffe au catalogue, ses agents et les tables V2 que le moteur lit et ecrit.</summary>
    private static async Task<Bases> PreparerAsync(string racine)
    {
        var commune = await BaseJetable.CreerAsync("EdMoteurCommune");
        var greffe = await BaseJetable.CreerAsync("EdMoteurGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Executer(greffe.Connexion, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EDI', N'Éditions');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_EDITIONS', 'Banc des éditions'), ('BANC_LECTURE', 'Banc : sans POOL_EDIT');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0
            FROM (VALUES (@a, 'Editions', 'BEDI'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = @a THEN 'BANC_EDITIONS' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'POOL_EDIT') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('POOL_EDIT', 'Pool d''édition lot 2', 'DLL');
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_EDITIONS', 'POOL_EDIT');
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc des éditions"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 du moteur, aux types de RIG_DEV (GDRG_FICHIER en image, comme la copie de dev).
        await Executer(greffe.Connexion, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3930001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL,
                GDRG_NB_PAGE int NULL);
            CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_LIBELLE varchar(100) NULL,
                MQTT_NUM_DOCUMENT_DOCX varchar(50) NULL);
            CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
                PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
                PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
                PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
                PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
            CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL,
                R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
            CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
                R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_DSRCS int NULL, PRCLL_NUM_PC varchar(10) NULL,
                PRCLL_TYPE_PC varchar(5) NULL, PRCLL_NOM_AFFAIRE varchar(255) NULL, PRCLL_DATE_OUVERTURE datetime NULL, PRCLL_DATE_SAUVEGARDE datetime NULL,
                PRCLL_DATE_SOLUTION datetime NULL, PRCLL_DATE_CLOTURE datetime NULL, PRCLL_CODE_SOLUTION varchar(5) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL,
                PRCLL_INSCRIT_REGISTRE_METIER bit NULL, PRCLL_NUM_RM varchar(20) NULL, PRCLL_DATE_CESS_PAIEMENT datetime NULL, PRCLL_DATE_ACTE datetime NULL,
                PRCLL_NOM_DEBITEUR_PRINCIPAL varchar(255) NULL);
            CREATE TABLE v2.CODE_SOLUTION (R_CODESOLUTI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODESOLUTI_SIMPLIFIE_EDIT varchar(100) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_SIMPLIFIE_EDIT varchar(100) NULL);
            CREATE TABLE v2.TYPE_PC (R_TYPEPC_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEPC_SIMPLIFIE_EDIT varchar(100) NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3930401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL,
                DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
                DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_PARAMETRE_GENERATION varchar(max) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL, DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL,
                DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL, DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL,
                DMNED_CODE_PROCESSUS varchar(40) NULL);
            INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
                'Grenoble', 'GRENOBLE', 'Greffe du Tribunal de Commerce de Grenoble|PL Firmin Gautier', 'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE',
                'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE', 'Palais de Justice Place Firmin Gautier CS 90150 - 38019 GRENOBLE CEDEX 1',
                '04.56.58.50.50', '04.56.58.50.00', 'Place Firmin Gautier');
            INSERT INTO v2.CODE_GREFFE VALUES ('9381', 'C', 'GTC Banc');
            INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');
            INSERT INTO v2.CODE_SOLUTION VALUES ('LIJI', 'liquidation judiciaire');
            INSERT INTO v2.CODE_CLOTURE VALUES ('CIA', 'clôture pour insuffisance d''actif');
            INSERT INTO v2.TYPE_PC VALUES ('3', 'liquidation judiciaire directe');
            SET IDENTITY_INSERT rcs.Demande ON;
            INSERT INTO rcs.Demande (Id, NumeroDemande, Etat, CreeLe, CodeFonction) VALUES (3930501, 'D2635200001', 'V', '20261201', 'EDIT_BANC');
            SET IDENTITY_INSERT rcs.Demande OFF;
            """);
        // Le greffe et le type de son tribunal : le moteur les lit dans ref.Greffe et ref.TypeGreffe (GreffeEditions.TribunalAsync), que l'import a
        // sens unique remplit depuis la V2 -- les lignes V2 ci-dessus y passent par le vrai moteur et ses regles (tests/Communs/ImportReferentiels.cs,
        // decision du lot 30). Puis la V2 dit AUTRE CHOSE (lot 34) : v2.TYPE_GREFFE et v2.CODE_GREFFE restent dans la base, faux, en piege.
        await ImportReferentiels.ImporterAsync(greffe.Connexion, "TYPE_GREFFE", "CODE_GREFFE");
        await Executer(greffe.Connexion, """
            UPDATE v2.TYPE_GREFFE SET R_TYPEGREFFE_NOM_GREFFE_MIN = 'Greffe perime de la V2', R_TYPEGREFFE_NOM_GREFFE_MAJ = 'GREFFE PERIME DE LA V2',
                R_TYPEGREFFE_NOM_TRIBUNAL_MIN = 'Tribunal perime de la V2', R_TYPEGREFFE_NOM_TRIBUNAL_MAJ = 'TRIBUNAL PERIME DE LA V2';
            UPDATE v2.CODE_GREFFE SET R_CODEGREFFE_DEVELOPPE_EDIT = 'GTC perime de la V2';
            """);
        return new Bases(commune, greffe);
    }

    /// <summary>Le serveur en memoire sur les deux bases.</summary>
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

    private static HttpClient Client(WebApplication app, string? compte)
    {
        var http = app.GetTestClient();
        if (compte is not null) http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return http;
    }

    private static async Task<(HttpStatusCode Statut, ResultatGeste? R)> Produire(HttpClient http, params int[] ids)
    {
        var reponse = await http.PostAsJsonAsync(RoutesEditions.ProduirePour(Greffe), new DemandeProduction(ids), Json);
        var corps = await reponse.Content.ReadAsStringAsync();
        ResultatGeste? r = null;
        try { r = JsonSerializer.Deserialize<ResultatGeste>(corps, Json); } catch (JsonException) { }
        return (reponse.StatusCode, r);
    }

    private static async Task<DocumentEdition?> Document(HttpClient http, int id)
        => await http.GetFromJsonAsync<DocumentEdition>(RoutesEcransGeneres.DocumentEditionPour(Greffe, id), Json);

    /// <summary>Une maquette et son document .docx dans la GED.</summary>
    private static async Task MaquetteAsync(Bases b, string code, byte[] docx)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, 'docx', @f, @nom, 'MAQUETTE.MQTT_NUM_DOCUMENT_DOCX', 'banc', SYSDATETIME());
            INSERT INTO v2.MAQUETTE (MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX) VALUES (@c, @c, @n);
            """, ("@n", numero), ("@f", Zip($"maquette{code}.docx", docx)), ("@nom", $"maquette{code}.docx"), ("@c", code));
    }

    /// <summary>Une edition ; rend son id.</summary>
    private static async Task<int> EditionAsync(Bases b, string libelle, string maquette, string phase, string? source = null, string? idSource = null,
        string? flux = null, string? destinataire = null, string? adresse = null, bool impression = true, bool afficher = false, string type = "FUSION_RIG",
        string? document = null)
        => int.Parse(await Valeur(b.Greffe.Connexion, """
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_MAQUETTE, DMNED_TYPE_GENERATION,
                DMNED_NUM_DOCUMENT_EDITION, DMNED_NUM_DOCUMENT_FLUX, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_DESIGNATION_DESTINATAIRE,
                DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_IMPRESSION, DMNED_AFF_AVANT_IMPRESSION, DMNED_CODE_PROCESSUS)
            OUTPUT INSERTED.DMNED_ID_DMNED
            VALUES (3930501, @p, @l, @m, @t, @d, @f, @s, @i, @dest, @adr, @imp, @aff, 'EDIT_PC')
            """, ("@p", phase), ("@l", libelle), ("@m", maquette), ("@t", type), ("@d", document), ("@f", flux), ("@s", source), ("@i", idSource),
            ("@dest", destinataire), ("@adr", adresse), ("@imp", impression), ("@aff", afficher)), CultureInfo.InvariantCulture);

    private static async Task<(string Phase, string Document, string Flux)> EtatAsync(Bases b, int id)
    {
        await using var cn = new SqlConnection(b.Greffe.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT ISNULL(DMNED_PHASE_TRAITEMENT, ''), ISNULL(DMNED_NUM_DOCUMENT_EDITION, ''), ISNULL(DMNED_NUM_DOCUMENT_FLUX, '') " +
                                             "FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetString(0), r.GetString(1), r.GetString(2));
    }

    // ================================================================ LA LETTRE DU BANC : une regle de fusion ou de mise en page par morceau

    private static string Lettre()
    {
        var p = new StringBuilder();
        p.Append(P(Simple("DesignationDestinataire")));
        p.Append(P(Champ("AdresseDestinataire")));
        p.Append(P(T("Fait à ") + Champ("VilleMin") + T(", le ") + Champ("Date")));
        p.Append(P(T("TRIBUNAL ") + Champ("TypeEtNomTribunalMin") + T(" / ") + Champ("TypeTribunalMaj") + T(" / ") + Champ("TypeGTC")));
        p.Append(P(T("AFFAIRE ") + Champ("TableStart:Affichage_PC") + Champ("TableStart:Infos_PC")
                   + Champ("AffichagePC-InfosPC-NomAffaire", "AffichagePC", "-", "InfosPC", "-", "NomAffaire  Content") + T(" N° ")
                   + Champ("AffichagePC-InfosPC-NumPC") + Champ("TableEnd:Infos_PC") + Champ("TableEnd:Affichage_PC")));
        p.Append(P(T("PARTIES ") + Champ("TableStart:Parties") + Champ("TableStart:Partie") + T("<") + Champ("Parties-Partie-Nom") + T(">")
                   + Champ("TableEnd:Partie") + Champ("TableEnd:Parties")));
        p.Append(P(T("AVANT") + Champ("TableStart:Absente") + T("TEXTEABSENT") + Champ("TableEnd:Absente") + T("APRES")));
        p.Append(P(Champ("TableStart:Note_seule") + T("NOTE ") + Champ("Texte") + Champ("TableEnd:Note_seule")));
        p.Append(P(Champ("TableStart:Affichage_PC") + T("SIEGE ") + Champ("AffichagePC-InfosPC-Adresse") + Champ("TableEnd:Affichage_PC")));
        p.Append(P(T("INCONNU[") + Champ("ChampInconnu") + T("]")));
        p.Append("<w:tbl><w:tblPr><w:tblStyle w:val=\"Grille\"/></w:tblPr><w:tblGrid><w:gridCol w:w=\"4500\"/><w:gridCol w:w=\"4500\"/></w:tblGrid>");
        p.Append("<w:tr><w:tc>" + P(T("ORGANE")) + "</w:tc><w:tc>" + P(T("QUALITE")) + "</w:tc></w:tr>");
        p.Append("<w:tr><w:tc>" + P(Champ("TableStart:Organes") + Champ("Organes-Organe-Nom")) + "</w:tc><w:tc>"
                 + P(Champ("Organes-Organe-Qualite") + Champ("TableEnd:Organes")) + "</w:tc></w:tr></w:tbl>");
        p.Append(P(Image("rIdImage", 457200, 457200)));
        p.Append(P("<w:r><w:br w:type=\"page\"/></w:r>"));
        p.Append(P(T("DEUXIEME PAGE")));
        return p.ToString();
    }

    private const string FluxLettre = """
        <?xml version="1.0" encoding="ISO-8859-1"?>
        <DOCUMENT LIBELLE="BANC"><ETAPE LIBELLE="Affichage PC"><OPERATION LIBELLE="Infos PC"><ULT LIBELLE="Nom Affaire" VALEUR="La SAS LETTRE BANC"/>
        <ULT LIBELLE="Num PC" VALEUR="2025RJ9002"/><ULT LIBELLE="Adresse" VALEUR="1 rue du Banc;cr;;lf;38000 GRENOBLE"/></OPERATION></ETAPE>
        <ETAPE LIBELLE="Parties"><OPERATION LIBELLE="Partie"><ULT LIBELLE="Nom" VALEUR="ALPHA"/></OPERATION><OPERATION LIBELLE="Partie">
        <ULT LIBELLE="Nom" VALEUR="BETA"/></OPERATION><OPERATION LIBELLE="Partie"><ULT LIBELLE="Nom" VALEUR="GAMMA"/></OPERATION></ETAPE>
        <ETAPE LIBELLE="Organes"><OPERATION LIBELLE="Organe"><ULT LIBELLE="Nom" VALEUR="Me ORGANE UN"/><ULT LIBELLE="Qualite" VALEUR="liquidateur"/></OPERATION></ETAPE>
        <ETAPE LIBELLE="Organes"><OPERATION LIBELLE="Organe"><ULT LIBELLE="Nom" VALEUR="Me ORGANE DEUX"/><ULT LIBELLE="Qualite" VALEUR="mandataire"/></OPERATION></ETAPE>
        <ETAPE LIBELLE="Divers"><OPERATION LIBELLE="Note seule"><ULT LIBELLE="Texte" VALEUR="ORPHELINE TROUVEE"/></OPERATION></ETAPE></DOCUMENT>
        """;

    private static string RacineDepot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    // ================================================================ LE BANC

    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        var racine = RacineDepot();
        await using var b = await PreparerAsync(racine);

        // La vraie maquette du greffe, la lettre du banc, son flux dans la GED.
        await MaquetteAsync(b, "3801_CERT_FAILLITE", await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Maquettes", "3801_CERT_FAILLITE.docx")));
        await MaquetteAsync(b, "BANC_LETTRE", Docx(Lettre(), P(T("ENTETE PREMIERE PAGE")), P(T("ENTETE PAGES SUIVANTES")),
                                                   P(T("Page ") + Page("PAGE") + T(" / ") + Page("NUMPAGES")), PngRouge()));
        var fluxLettre = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(b.Greffe.Connexion, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_REFERENCE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (@n, 'xml', @f, @nom, 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX', 'banc', SYSDATETIME())
            """, ("@n", fluxLettre), ("@f", Zip(fluxLettre + ".xml", Encoding.Latin1.GetBytes(FluxLettre))), ("@nom", fluxLettre + ".xml"));

        // L'affaire : une liquidation judiciaire cloturee, son dossier RCS et son entreprise (ceux de la V3).
        await LiensDuJeu.PoserAsync(b.Greffe.Connexion, () => Executer(b.Greffe.Connexion, """
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3930301, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
                (3930301, 3930301, '418900001', NULL, 'BANC FAILLITE', 'RL');
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
                (3930201, 3930301, 'B1', '2020B09001', '418900001', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_TYPE_PC, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE,
                PRCLL_DATE_SOLUTION, PRCLL_DATE_CLOTURE, PRCLL_CODE_SOLUTION, PRCLL_CODE_CLOTURE, PRCLL_INSCRIT_REGISTRE_METIER)
            VALUES (3930101, 3930201, '2025RJ9001', '3', 'La SARL BANC FAILLITE', '20250702', '20250702', '20260224', 'LIJI', 'CIA', 0);
            """));

        // Les editions : quatre a produire, six qui ne se produisent pas, une non choisie.
        var e1 = await EditionAsync(b, "Certificat de faillite", "3801_CERT_FAILLITE", "C", "PROC_COLL", "3930101", destinataire: "Document interne");
        var e2 = await EditionAsync(b, "Lettre du banc", "BANC_LETTRE", "I", flux: fluxLettre, destinataire: "Maître Alice DUPONT",
                                    adresse: "12 rue des Alpes\r\n38000 GRENOBLE");
        var e3 = await EditionAsync(b, "Lettre du banc", "BANC_LETTRE", "I", flux: fluxLettre, destinataire: "Société BETA COURRIEL",
                                    adresse: "5 avenue du Coffre", impression: false);
        var e4 = await EditionAsync(b, "Lettre du banc", "BANC_LETTRE", "CZ", flux: fluxLettre, destinataire: "Greffier AFFICHE", afficher: true);
        var e5 = await EditionAsync(b, "Maquette absente", "INEXISTANTE", "C", flux: fluxLettre);
        var e6 = await EditionAsync(b, "Sans données", "BANC_LETTRE", "C", "INSCRIPTION", "12");
        var e7 = await EditionAsync(b, "État Crystal", "BANC_LETTRE", "C", flux: fluxLettre, type: "FUSION_CRYSTAL");
        var e8 = await EditionAsync(b, "En cours", "BANC_LETTRE", "IT", flux: fluxLettre);
        var e9 = await EditionAsync(b, "Déjà produite", "BANC_LETTRE", "P", flux: fluxLettre, document: "DOC-DEJA");
        var e10 = await EditionAsync(b, "Émise", "BANC_LETTRE", "E", flux: fluxLettre);
        var e11 = await EditionAsync(b, "Lettre non choisie", "BANC_LETTRE", "C", flux: fluxLettre, destinataire: "Maître NON CHOISI");

        await using var app = await ServeurAsync(b);
        var http = Client(app, Agent);
        async Task<int> Ged() => int.Parse(await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM v2.GED_RIG"), CultureInfo.InvariantCulture);
        async Task<int> Journal() => int.Parse(await Valeur(b.Greffe.Connexion, "SELECT COUNT(*) FROM soc.Journal WHERE Ecran = @e AND Famille = 'demande'",
                                                            ("@e", "Éditions de l'affaire")), CultureInfo.InvariantCulture);
        var ged0 = await Ged();

        // --- SED-001 CA06 : la fonction POOL_EDIT ouvre la production ; un agent sans elle, ou inconnu du greffe, ne produit rien.
        var (sSans, _) = await Produire(Client(app, Lecteur), e2);
        var (sInconnu, _) = await Produire(Client(app, "banc.inconnu"), e2);
        exiger(sSans == HttpStatusCode.Forbidden && sInconnu == HttpStatusCode.Forbidden && await Ged() == ged0 && (await EtatAsync(b, e2)).Phase == "I",
            $"SED-001 CA06 : sans POOL_EDIT ({(int)sSans}) ou inconnu ({(int)sInconnu}) : refusé, rien d'écrit");

        // --- SED-001 CA05 : six editions qui ne se produisent pas -- chacune son motif, rien d'ecrit.
        var (sRefus, refus) = await Produire(http, e5, e6, e7, e8, e9, e10);
        string Motif(ResultatGeste? r, int id) => r?.Erreurs.FirstOrDefault(x => x.Id == id.ToString(CultureInfo.InvariantCulture))?.Message ?? "";
        exiger(sRefus == HttpStatusCode.UnprocessableEntity && refus is { Fait: false } && refus.Erreurs.Length == 6 && await Ged() == ged0,
            $"SED-001 CA05 : six éditions non produisibles -> 422, une erreur par ligne, rien d'écrit ({(int)sRefus}, {refus?.Erreurs.Length})");
        exiger(Motif(refus, e5) == "la maquette (INEXISTANTE) n'existe pas", $"SED-001 CA05 : maquette absente, motif de RIG v2 (« {Motif(refus, e5)} »)");
        exiger(Motif(refus, e6).StartsWith("On a pas de flux de donnees", StringComparison.Ordinal) && Motif(refus, e6).Contains("INSCRIPTION"),
            $"SED-001 CA05 : entité sans données, motif de RIG v2 (« {Motif(refus, e6)} »)");
        exiger(Motif(refus, e7).Contains("FUSION_CRYSTAL"), $"SED-001 CA05 : un état Crystal n'est pas produit par la V3 (« {Motif(refus, e7)} »)");
        exiger(Motif(refus, e8).Contains("en cours"), $"SED-001 CA05 : une édition en cours ne se produit pas deux fois (« {Motif(refus, e8)} »)");
        exiger(Motif(refus, e9).Contains("déjà produit"), $"SED-001 CA05 : une édition déjà produite ne se refait pas (« {Motif(refus, e9)} »)");
        exiger(Motif(refus, e10).Contains("émise"), $"SED-001 CA05 : une édition émise ne se produit plus (« {Motif(refus, e10)} »)");

        // --- La production : quatre documents et une edition refusee dans le meme envoi (elle n'empeche pas les autres).
        var journal0 = await Journal();
        var (sProd, prod) = await Produire(http, e1, e2, e3, e4, e5);
        exiger(sProd == HttpStatusCode.OK && prod is { Fait: true } && prod.Editions.Count(x => x.Produite) == 4 && prod.Erreurs.Length == 1
               && prod.Erreurs[0].Id == e5.ToString(CultureInfo.InvariantCulture),
            $"SED-001 CA05 : quatre documents produits, la maquette absente refusée à part ({(int)sProd} « {prod?.Message} »)");
        var etats = new Dictionary<int, (string Phase, string Document, string Flux)>();
        foreach (var id in new[] { e1, e2, e3, e4, e5, e11 }) etats[id] = await EtatAsync(b, id);

        // --- SED-001 CA04 : le PDF est range dans GED_RIG, l'edition avance de phase, le geste est au journal.
        var pdfsEnGed = int.Parse(await Valeur(b.Greffe.Connexion,
            "SELECT COUNT(*) FROM v2.GED_RIG WHERE GDRG_EXTENSION = 'pdf' AND GDRG_REFERENCE = 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION' AND GDRG_NB_PAGE > 0"),
            CultureInfo.InvariantCulture);
        exiger(pdfsEnGed == 4 && new[] { e1, e2, e3, e4 }.All(i => etats[i].Document.Length > 0) && etats[e5].Document.Length == 0,
            $"SED-001 CA04 : quatre PDF dans GED_RIG, attachés à leur édition (DMNED_NUM_DOCUMENT_EDITION) ; {pdfsEnGed} PDF");
        exiger(await Journal() - journal0 == 4, $"SED-001 CA04 : quatre gestes « a modifié » au journal ({await Journal() - journal0})");

        // --- SED-002 CA03 : le canal choisi decide de la suite, comme le service de RIG v2 (SetPhaseGenere).
        exiger(etats[e1].Phase == "P" && etats[e2].Phase == "P" && etats[e3].Phase == "E" && etats[e4].Phase == "G",
            $"SED-002 CA03 : imprimée -> P, non imprimée (courriel, coffre) -> E, affichée avant impression -> G ({etats[e1].Phase} {etats[e2].Phase} {etats[e3].Phase} {etats[e4].Phase})");

        // --- SED-002 CA01 : seule l'edition choisie est produite ; celle qu'on n'a pas choisie attend toujours.
        exiger(etats[e11] is { Phase: "C", Document: "" }, $"SED-002 CA01 : l'édition non choisie reste à produire ({etats[e11].Phase})");

        // --- SED-001 CA03 : les donnees -- composees pour l'entite source (PROC_COLL) et rangees dans la GED ; le flux de la GED sinon.
        var fluxE1 = etats[e1].Flux.Length == 0 ? "" : await Valeur(b.Greffe.Connexion,
            "SELECT GDRG_NOM_FICHIER FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n AND GDRG_EXTENSION = 'xml' AND GDRG_REFERENCE = 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX'",
            ("@n", etats[e1].Flux));
        exiger(fluxE1.EndsWith(".xml", StringComparison.Ordinal) && etats[e2].Flux == fluxLettre,
            $"SED-001 CA03 : le flux composé pour PROC_COLL est rangé dans la GED ({fluxE1}) ; la lettre garde le sien");

        // --- SED-001 CA01 : le vrai certificat de faillite du greffe, sur l'affaire, relu dans son PDF.
        var doc1 = await Document(http, e1);
        exiger(doc1 is { Type: "application/pdf", Contenu.Length: > 1000 }, $"SED-001 CA01 : le document produit se relit en PDF ({doc1?.Type}, {doc1?.Motif})");
        if (doc1?.Contenu is { } pdf1)
        {
            using var lu = PdfDocument.Open(pdf1);
            var texte = string.Join(" ", lu.GetPages().Select(Texte));
            string[] attendus = ["CERTIFICAT DE FAILLITE", "tribunal de commerce de GRENOBLE", "La SARL BANC FAILLITE", "2025RJ9001", "418 900 001",
                                 "redressement judiciaire en date du 02/07/2025", "liquidation judiciaire en date du 02/07/2025",
                                 "clôture pour insuffisance d'actif en date du 24/02/2026", "Fait à GRENOBLE, le " + Aujourdhui,
                                 "Palais de Justice Place Firmin Gautier", "04.56.58.50.50"];
            var manquants = attendus.Where(a => !Serre(texte).Contains(Serre(a), StringComparison.Ordinal)).ToList();
            exiger(manquants.Count == 0, $"SED-001 CA01 : 3801_CERT_FAILLITE sur 2025RJ9001 : nom, numéro, SIREN, dates, libellés, greffe -- manquants : {string.Join(" | ", manquants)}");
            exiger(!texte.Contains("[-", StringComparison.Ordinal) && !texte.Contains("TableStart", StringComparison.Ordinal) && !texte.Contains("{~", StringComparison.Ordinal),
                "SED-001 CA01 : aucun code ni marque de champ ne reste dans le certificat");
        }

        // --- SED-001 CA02 et CA07, SED-002 CA02 : la lettre du banc, pour chacun de ses destinataires.
        var doc2 = await Document(http, e2);
        if (doc2?.Contenu is not { } pdf2)
        {
            exiger(false, $"SED-001 CA02 : la lettre se relit ({doc2?.Motif})");
            return;
        }
        using (var lu = PdfDocument.Open(pdf2))
        {
            var pages = lu.GetPages().ToList();
            var t1 = Texte(pages[0]);
            var t2 = pages.Count > 1 ? Texte(pages[1]) : "";
            exiger(Serre(t1).Contains(Serre("AFFAIRE La SAS LETTRE BANC N° 2025RJ9002"), StringComparison.Ordinal),
                "SED-001 CA02 : région d'étape et d'opération, champ composé coupé en courses (AffichagePC-InfosPC-NomAffaire)");
            exiger(Serre(t1).Contains("PARTIES<ALPHA><BETA><GAMMA>", StringComparison.Ordinal), $"SED-001 CA02 : une région répétée trois fois, dans l'ordre du flux");
            exiger(Serre(t1).Contains("AVANTAPRES", StringComparison.Ordinal) && !t1.Contains("TEXTEABSENT", StringComparison.Ordinal),
                "SED-001 CA02 : une région sans donnée disparaît avec son texte");
            exiger(Serre(t1).Contains("NOTEORPHELINETROUVEE", StringComparison.Ordinal), "SED-001 CA02 : une opération orpheline (sans son étape) est trouvée");
            exiger(Serre(t1).Contains("INCONNU[]", StringComparison.Ordinal), "SED-001 CA02 : un champ inconnu est vide");
            exiger(Serre(t1).Contains("Me ORGANE UN".Replace(" ", "") + "liquidateur", StringComparison.Ordinal)
                   && Serre(t1).Contains("MeORGANEDEUXmandataire", StringComparison.Ordinal),
                "SED-001 CA02 : une ligne de tableau répétée par étape (deux organes)");
            var mots = pages[0].GetWords().ToList();
            double Y(string mot, int apres = 0) => mots.Skip(apres).FirstOrDefault(w => w.Text == mot)?.BoundingBox.Bottom ?? double.NaN;
            var iSiege = mots.FindIndex(w => w.Text == "SIEGE");
            exiger(iSiege >= 0 && Math.Abs(Y("Banc", iSiege) - Y("38000", iSiege)) > 5,
                "SED-001 CA02 : une valeur « ;cr;;lf; » s'écrit sur deux lignes (adresse du siège)");
            exiger(Serre(t1).Contains(Serre("Fait à Grenoble, le " + Aujourdhui), StringComparison.Ordinal),
                "SED-001 CA02 : les valeurs du greffe (VilleMin de PARAM_EDITIONS) et la date de génération");
            // Lot 34 : une seule source pour le tribunal du greffe. v2.TYPE_GREFFE et v2.CODE_GREFFE disent « perime » (X), ref.TypeGreffe et ref.Greffe
            // disent le vrai (Y) : le document montre Y. Rebrancher la lecture sur la V2 (GreffeEditions.TribunalAsync) rend ce controle rouge.
            var iTribunal = t1.IndexOf("TRIBUNAL ", StringComparison.Ordinal);
            var tribunal = iTribunal < 0 ? "" : t1[iTribunal..Math.Min(t1.Length, iTribunal + 90)];
            exiger(Serre(t1).Contains(Serre("TRIBUNAL Tribunal de Commerce de Grenoble / TRIBUNAL DE COMMERCE / GTC Banc"), StringComparison.Ordinal)
                   && !t1.Contains("perime", StringComparison.OrdinalIgnoreCase),
                $"SED-001 CA02 : le tribunal du greffe dans le document (TypeEtNomTribunalMin, TypeTribunalMaj, TypeGTC) vient de ref.TypeGreffe et ref.Greffe, " +
                $"pas de v2.TYPE_GREFFE ni v2.CODE_GREFFE qui disent « perime » -- « {tribunal} »");
            // SED-002 CA02 : le document porte SON destinataire, sur ses deux lignes d'adresse.
            exiger(Serre(t1).StartsWith(Serre("ENTETE PREMIERE PAGE Maître Alice DUPONT 12 rue des Alpes 38000 GRENOBLE"), StringComparison.Ordinal),
                $"SED-002 CA02 : le destinataire choisi (désignation, adresse) est celui du document -- « {t1[..Math.Min(90, t1.Length)]} »");
            // SED-001 CA07 : deux pages, l'en-tete de premiere page puis celui des suivantes, le pied pagine, l'image.
            exiger(pages.Count == 2 && Serre(t2).Contains("DEUXIEMEPAGE", StringComparison.Ordinal),
                $"SED-001 CA07 : le saut de page fait deux pages ({pages.Count})");
            exiger(!t1.Contains("SUIVANTES", StringComparison.Ordinal) && t2.Contains("ENTETE PAGES SUIVANTES", StringComparison.Ordinal)
                   && !t2.Contains("PREMIERE", StringComparison.Ordinal),
                "SED-001 CA07 : en-tête de première page, puis celui des pages suivantes (w:titlePg)");
            exiger(Serre(t1).Contains("Page1/2", StringComparison.Ordinal) && Serre(t2).Contains("Page2/2", StringComparison.Ordinal),
                "SED-001 CA07 : le pied de page numérote « Page n / N » (PAGE, NUMPAGES)");
            exiger(pages[0].GetImages().Any(), "SED-001 CA07 : l'image de la maquette est dans le PDF");
        }
        var doc3 = await Document(http, e3);
        var doc4 = await Document(http, e4);
        string Debut(DocumentEdition? d)
        {
            if (d?.Contenu is not { } c) return "";
            using var l = PdfDocument.Open(c);
            return Texte(l.GetPage(1));
        }
        exiger(Serre(Debut(doc3)).Contains(Serre("Société BETA COURRIEL 5 avenue du Coffre"), StringComparison.Ordinal)
               && !Debut(doc3).Contains("DUPONT", StringComparison.Ordinal) && Debut(doc4).Contains("Greffier AFFICHE", StringComparison.Ordinal),
            "SED-002 CA02 : un document par destinataire, chacun le sien");
        var doc1Texte = doc1?.Contenu is { } c1 ? Debut(doc1) : "";
        exiger(!doc1Texte.Contains("Document interne", StringComparison.Ordinal), "SED-002 CA02 : « Document interne » n'a ni désignation ni adresse");

        // --- SED-001 CA05 : un document produit ne se refait pas.
        var (sBis, bis) = await Produire(http, e1);
        exiger(sBis == HttpStatusCode.UnprocessableEntity && Motif(bis, e1).Contains("déjà produit") && (await EtatAsync(b, e1)).Document == etats[e1].Document,
            $"SED-001 CA05 : produire deux fois le même document est refusé ({(int)sBis})");

        // --- SED-002 CA04 : a la validation (« Envoyer »), le pont fait produire les editions qui attendent -- pas celle en cours, ni celle
        // deja produite -- et la barre le dit.
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        static EditionAttenteLue Lue(int id, string phase, bool enCours = false)
            => new(id, 3930501, "D2635200001", "EDIT_PC", new DestinataireAttente("X", "", "NORMAL"), "Lettre", phase, "", enCours, "", "",
                   new ImpressionAttente(true, 1, "", true, true), new CanalAttente(false, "", "", true), new CanalAttente(false, "", "", true),
                   new CanalAttente(false, "", "", true));
        var ged1 = await Ged();
        var rien = await ProductionALaValidation.ProduireAsync(client, Greffe, [Lue(e8, "IT", enCours: true), Lue(e9, "P")]);
        exiger(rien is null && await Ged() == ged1, $"SED-002 CA04 : rien à produire (en cours, déjà produite) -> aucun appel, rien d'écrit (« {rien} »)");
        var avis = await ProductionALaValidation.ProduireAsync(client, Greffe, [Lue(e11, "C"), Lue(e8, "IT", enCours: true), Lue(e9, "P")]);
        var e11Apres = await EtatAsync(b, e11);
        exiger(avis == "1 document produit." && e11Apres is { Phase: "P", Document.Length: > 0 } && (await EtatAsync(b, e8)).Phase == "IT",
            $"SED-002 CA04 : à la validation, seule l'édition qui attend est produite ; la barre dit « {avis} » ({e11Apres.Phase})");
        var avisRefus = await ProductionALaValidation.ProduireAsync(client, Greffe, [Lue(e5, "C")]);
        exiger(avisRefus == "Aucun document produit : la maquette (INEXISTANTE) n'existe pas.",
            $"SED-002 CA04 : un document qui ne se produit pas, la barre dit pourquoi (« {avisRefus} »)");
    }

    // ================================================================ LA COPIE DE DEV : un vrai document sur une vraie affaire

    /// <summary>
    /// Le PDF de la maquette <paramref name="maquette"/> sur la procedure collective <paramref name="idPc"/> de la COPIE DE DEV : la maquette,
    /// PARAM_EDITIONS, le greffe, la PC, ses libelles, son dossier et son entreprise sont LUS dans la base V3 de la copie (SELECT seul), recopies
    /// dans une base jetable, puis produits par la route ; le PDF est ecrit dans <paramref name="sortie"/> et son texte affiche.
    /// </summary>
    internal static async Task CopieDevAsync(Action<bool, string> exiger, string sortie, string maquette, int idPc)
    {
        var reglages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(reglages));
        var baseV3 = json.RootElement.GetProperty("baseV3").GetString()!;
        var greffeDev = json.RootElement.GetProperty("greffe").GetString()!;
        var source = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = baseV3, ApplicationIntent = ApplicationIntent.ReadOnly };
        Console.WriteLine($"Copie de dev : {source.DataSource} / {baseV3} (lecture seule), greffe {greffeDev}, maquette {maquette}, PC {idPc}");

        await using var b = await PreparerAsync(RacineDepot());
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
        await Executer(b.Greffe.Connexion, "DELETE FROM v2.PARAM_EDITIONS; DELETE FROM ref.Greffe; DELETE FROM ref.TypeGreffe; " +
                                           "DELETE FROM v2.CODE_SOLUTION; DELETE FROM v2.CODE_CLOTURE; DELETE FROM v2.TYPE_PC;");
        await Copier("SELECT TOP (1) * FROM v2.PARAM_EDITIONS", "v2.PARAM_EDITIONS");
        // Le greffe et son tribunal au modele cible (REF-002), comme le moteur les lit : ref.TypeGreffe, puis la ligne ref.Greffe du greffe de la copie.
        await Copier("SELECT Code, Libelle, NomGreffeMinuscule, NomGreffeMajuscule, NomTribunalMinuscule, NomTribunalMajuscule FROM ref.TypeGreffe", "ref.TypeGreffe");
        await Copier("SELECT @g AS Code, TypeGreffe, LibelleDeveloppe FROM ref.Greffe WHERE Code = @dev", "ref.Greffe", ("@g", Greffe), ("@dev", greffeDev));
        await Copier("SELECT R_CODESOLUTI_VALEUR, R_CODESOLUTI_SIMPLIFIE_EDIT FROM v2.CODE_SOLUTION", "v2.CODE_SOLUTION");
        await Copier("SELECT R_CODECLOTUR_VALEUR, R_CODECLOTUR_SIMPLIFIE_EDIT FROM v2.CODE_CLOTURE", "v2.CODE_CLOTURE");
        await Copier("SELECT R_TYPEPC_VALEUR, R_TYPEPC_SIMPLIFIE_EDIT FROM v2.TYPE_PC", "v2.TYPE_PC");
        await Copier("""
            SELECT PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_TYPE_PC, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_DATE_SAUVEGARDE,
                   PRCLL_DATE_SOLUTION, PRCLL_DATE_CLOTURE, PRCLL_CODE_SOLUTION, PRCLL_CODE_CLOTURE, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_NUM_RM,
                   PRCLL_DATE_CESS_PAIEMENT, PRCLL_DATE_ACTE, PRCLL_NOM_DEBITEUR_PRINCIPAL
            FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @id
            """, "v2.PROCEDURE_COLLECTIVE", ("@id", idPc));
        await Copier("SELECT q.* FROM rcs.Personne AS q JOIN rcs.Identite AS e ON e.IdPersonne = q.Id JOIN rcs.Dossier AS d ON d.IdIdentite = e.Id JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_DSRCS = d.Id WHERE p.PRCLL_ID_PRCLL = @id",
                     "rcs.Personne", ("@id", idPc));
        await Copier("SELECT e.* FROM rcs.Identite AS e JOIN rcs.Dossier AS d ON d.IdIdentite = e.Id JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_DSRCS = d.Id WHERE p.PRCLL_ID_PRCLL = @id",
                     "rcs.Identite", ("@id", idPc));
        await Copier("SELECT d.* FROM rcs.Dossier AS d JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_DSRCS = d.Id WHERE p.PRCLL_ID_PRCLL = @id",
                     "rcs.Dossier", ("@id", idPc));
        await Copier("""
            SELECT g.GDRG_NUM_DOCUMENT, g.GDRG_EXTENSION, g.GDRG_FICHIER, g.GDRG_NOM_FICHIER, g.GDRG_REFERENCE, g.GDRG_LOGIN_NT_ARCHIVAGE, g.GDRG_DATE_ARCHIVAGE
            FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT_DOCX WHERE m.MQTT_CODE_MAQUETTE = @m
            """, "v2.GED_RIG", ("@m", maquette));
        await Copier("SELECT MQTT_CODE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT_DOCX FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @m", "v2.MAQUETTE", ("@m", maquette));
        var affaire = await Valeur(b.Greffe.Connexion, "SELECT PRCLL_NUM_PC + ' ' + PRCLL_NOM_AFFAIRE FROM v2.PROCEDURE_COLLECTIVE");
        exiger(affaire.Length > 0, $"copie de dev : l'affaire {idPc} est lue ({affaire})");

        var id = await EditionAsync(b, "Certificat de faillite", maquette, "C", "PROC_COLL", idPc.ToString(CultureInfo.InvariantCulture), destinataire: "Document interne");
        await using var app = await ServeurAsync(b);
        var http = Client(app, Agent);
        var (statut, r) = await Produire(http, id);
        exiger(statut == HttpStatusCode.OK && r is { Fait: true }, $"copie de dev : le document est produit par la route ({(int)statut} « {r?.Message} » {string.Join(" ; ", r?.Erreurs.Select(x => x.Message) ?? [])})");
        var document = await Document(http, id);
        if (document?.Contenu is not { } pdf)
        {
            exiger(false, $"copie de dev : le document se relit ({document?.Motif})");
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sortie))!);
        await File.WriteAllBytesAsync(sortie, pdf);
        using var lu = PdfDocument.Open(pdf);
        Console.WriteLine($"PDF écrit : {Path.GetFullPath(sortie)} ({pdf.Length} octets, {lu.NumberOfPages} page(s)) ; son texte :");
        foreach (var page in lu.GetPages()) Console.WriteLine("  | " + Texte(page));
        exiger(document.Type == "application/pdf" && lu.NumberOfPages >= 1, "copie de dev : un vrai PDF, relu par PdfPig");
    }
}
