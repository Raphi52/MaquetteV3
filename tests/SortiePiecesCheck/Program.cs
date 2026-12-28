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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Impression;

// IMPRIMER ET ENVOYER PAR MAIL LES PIÈCES D'UN DOSSIER DU GREFFE (24/12/2026, conv-3132 ; Serveur/Socle/EcransMain/SortiePieces.cs).
//
// Chaque document a SA largeur de page : ce qui sort de l'imprimante ou s'ouvre depuis le courriel dit donc quelle pièce c'est, dans quel ordre, en combien
// d'exemplaires. CE QUI REND LE BANC ROUGE : la mauvaise pièce, ou une pièce oubliée ; un seul courriel pour deux destinataires ; un refus qui laisse une demande,
// une édition ou une feuille derrière lui ; une pièce d'origine modifiée ; un envoi en panne dit comme parti ; un agent sans la fonction de RIG v2.
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK    : " : "ECHEC : ") + quoi);
    if (!ok) echecs.Add(quoi);
}

try { await Banc.JouerAsync(Exiger); }
catch (Exception e)
{
    echecs.Add("exception : " + e.Message);
    Console.WriteLine("ECHEC : " + e);
}
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "SortiePiecesCheck : tout est vert." : $"SortiePiecesCheck : {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

internal static class Banc
{
    private const string Greffe = "9386", Agent = "banc.sortie", Lecteur = "banc.lecteur";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid Statuts = Guid.Parse("11111111-2222-3333-4444-555555555501"), Bilan = Guid.Parse("11111111-2222-3333-4444-555555555502"),
                                 PasReprise = Guid.Parse("11111111-2222-3333-4444-555555555599");
    private static string Base = "", Commune = "";

    // ---- La base ----

    private static async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string> Valeur(string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(Base);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Tout ce qu'un geste écrit, compté : un refus ne change rien.</summary>
    private static Task<string> Etat() => Valeur("""
        SELECT CONCAT((SELECT COUNT(*) FROM v2.DEMANDE), '/', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '/', (SELECT COUNT(*) FROM v2.GED_RIG), '/',
                      (SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION), '/', (SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL), '/', (SELECT COUNT(*) FROM soc.Journal))
        """);

    private static async Task PreparerAsync(string racine)
    {
        await Executer(Base, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'RCS', 'Registre');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_SORTIE', 'Banc : le registre'), ('BANC_LECTURE', 'Banc : sans fonction');
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT v.Compte, 'BANC', v.Prenom, v.Abrege, 'M.', @g, s.Id, 0 FROM (VALUES (@a, 'Sortie', 'BSOR'), (@l, 'Lecteur', 'BLEC')) v (Compte, Prenom, Abrege) CROSS JOIN soc.Service s;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = @a THEN 'BANC_SORTIE' ELSE 'BANC_LECTURE' END FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) SELECT v.Code, v.Code, 'DLL' FROM (VALUES ('VJUD'), ('VGED')) v (Code)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_SORTIE', 'VGED');
            INSERT INTO soc.ModeleMessage (Type, Sujet, Corps, CorpsHtml, Expediteur, Copie, Lot1, Lot2, LibelleEcran, SignatureActive, Signature) VALUES
                ('PIECE', 'Votre pièce', 'Bonjour,|voici votre pièce.|$PieceJointe$', 0, 'greffe@banc.example', NULL, 1, 1, 'Une pièce', 0, NULL),
                ('HTML', 'Mis en forme', '<p>Bonjour <b>Maître</b></p>$PieceJointe$', 1, 'greffe@banc.example', NULL, 1, 1, 'Mis en forme', 0, NULL),
                ('AMITEL', 'Réservé', 'x', 0, 'greffe@banc.example', NULL, 1, 1, 'Réservé', 0, NULL),
                ('VARIABLES', 'Affaire $$NumeroEtNomAffaireJud', 'Bonjour,|$$LibelleDocument de $$EntiteMere.PRCLL_NOM_AFFAIRE.|Facture : $$demande.facture.factu_numero_facture;', 0, 'greffe@banc.example', NULL, 1, 1, 'À variables', 0, NULL),
                ('VARIABLES_HTML', 'Une pièce', '<p>Affaire <b>$$NomAffaireJud</b></p>$PieceJointe$', 1, 'greffe@banc.example', NULL, 1, 1, 'À variables, mis en forme', 0, NULL);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut)
            SELECT 'DMD', v.Annee, 'LAQC', 2, 'D', 5, 1 FROM (VALUES (YEAR(GETDATE())), (YEAR(GETDATE()) + 1)) v (Annee);
            CREATE TABLE v2.EMAIL_MODEL (EMAILMOD_TYPE varchar(50) NOT NULL PRIMARY KEY, EMAILMOD_LIBELLE_ECRAN varchar(100) NULL, EMAILMOD_ONLY_AMITEL bit NOT NULL DEFAULT 0);
            INSERT INTO v2.EMAIL_MODEL VALUES ('PIECE', 'Une pièce', 0), ('HTML', 'Mis en forme', 0), ('VARIABLES', 'À variables', 0), ('VARIABLES_HTML', 'À variables, mis en forme', 0), ('AMITEL', 'Réservé', 1), ('DISPARU', 'Absent de la messagerie', 0);
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(1, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL, GDRG_EXTENSION varchar(10) NOT NULL,
                GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL, GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL,
                GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_DATE_FICHIER_PDF datetime NULL, GDRG_NB_PAGE int NULL, GDRG_GUID_VIDIGED uniqueidentifier NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_CODE_PROSS varchar(20) NULL,
                DMND_ETAT_DEMANDE varchar(2) NULL, DMND_NOM varchar(255) NULL, DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL, DMND_EN_COURS bit NULL,
                DMND_NOM_UTILISATEUR varchar(255) NULL);
            CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_PHASE_TRAITEMENT varchar(10) NULL,
                DMNED_ETAT_EMISSION varchar(5) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL,
                DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL, DMNED_NUM_GROUPE varchar(40) NULL,
                DMNED_NUM_ORDRE_GROUPE int NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_IMPRIMANTE varchar(255) NULL, DMNED_DATE_CREATION datetime NULL,
                DMNED_UTILISATEUR varchar(50) NULL, DMNED_ENVOI_PAR_MAIL bit NULL, DMNED_EMAIL_TYPE varchar(40) NULL, DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(max) NULL,
                DMNED_EMAIL_SUJET varchar(200) NULL, DMNED_EMAIL_CORPS varchar(4000) NULL, DMNED_PARAMETRAGE_COPIE_CONFORME varchar(40) NULL);
            CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NULL, DMEEE_TYPE varchar(40) NULL,
                DMEEE_SUJET varchar(200) NULL, DMEEE_CORPS varchar(4000) NULL, DMEEE_FROM varchar(200) NULL, DMEEE_COPY_TO varchar(max) NULL, DMEEE_CORPS_HTML bit NOT NULL,
                DMEEE_TO varchar(max) NULL, DMEEE_DATE_CREATION datetime NOT NULL, DMEEE_DATE_ENVOI datetime NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_RETRY int NULL,
                DMEEE_DATE_RETRY datetime NULL, DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL, DMEEE_DATE_ANNULATION datetime NULL, DMEEE_AUTEUR_ANNULATION varchar(50) NULL);
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(40) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL, GPIMP_DATE_DEBUT datetime NULL,
                GPIMP_DATE_FIN datetime NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL, GPIMP_NB_TENTATIVES tinyint NULL, GPIMP_PHASE_TRAITEMENT varchar(10) NOT NULL);
            CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL, IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
            INSERT INTO v2.IMPRIMANTE_EDITION VALUES ('Production', 'COPIEUR-RCS', 0), ('Guichet', 'ACCUEIL', 0), ('BROUILLON', 'ACCUEIL', 0), ('Amitel', 'AMITEL-7', 1), ('Sans port', '', 0);
            """, ("@g", Greffe), ("@a", Agent), ("@l", Lecteur));
    }

    // ---- Les documents : une largeur de page par pièce ----

    private static byte[] Pdf(int largeur, int pages)
    {
        using var d = new PdfDocument();
        for (var i = 0; i < pages; i++) d.AddPage(new PdfPage { Width = PdfSharp.Drawing.XUnit.FromPoint(largeur), Height = PdfSharp.Drawing.XUnit.FromPoint(500) });
        using var m = new MemoryStream();
        d.Save(m);
        return m.ToArray();
    }

    private static int[] Largeurs(string fichier)
    {
        using var d = PdfReader.Open(fichier, PdfDocumentOpenMode.Import);
        return [.. d.Pages.Cast<PdfPage>().Select(p => (int)Math.Round(p.Width.Point))];
    }

    private static async Task<string> RangerAsync(byte[] contenu, string extension, Guid? numerisee)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var e = z.CreateEntry("piece." + extension).Open()) e.Write(contenu);
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        await Executer(Base, """
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE, GDRG_GUID_VIDIGED)
            VALUES (@n, @x, @f, 'piece.' + @x, 'banc', '2025-01-01', @guid)
            """, ("@n", numero), ("@x", extension), ("@f", m.ToArray()), ("@guid", numerisee));
        return numero;
    }

    private static Task<string> Empreinte(Guid piece) => Valeur("SELECT CONVERT(varchar(64), HASHBYTES('SHA2_256', CONVERT(varbinary(max), GDRG_FICHIER)), 2) FROM v2.GED_RIG WHERE GDRG_GUID_VIDIGED = @g", ("@g", piece));

    // ---- Les courriels rangés par le canal simulé ----

    private sealed record Courriel(string Entetes, string Corps)
    {
        public string Receveur => Regex.Match(Entetes, @"^X-Receiver:\s*(\S+)", RegexOptions.Multiline).Groups[1].Value;
        public string Objet => Regex.Match(Entetes, @"^Subject:\s*(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
        public int[] Pieces => [.. Regex.Matches(Corps, @"href=['""]([^'""]+)['""]").Select(m => new Uri(WebUtility.HtmlDecode(m.Groups[1].Value)).LocalPath).Distinct().SelectMany(Largeurs)];
    }

    private static Courriel Lire(string fichier)
    {
        var texte = File.ReadAllText(fichier).Replace("\r\n", "\n", StringComparison.Ordinal);
        var coupure = texte.IndexOf("\n\n", StringComparison.Ordinal);
        string Mots(string t) => Regex.Replace(t, @"=\?utf-8\?(B|Q)\?([^?]*)\?=", m => m.Groups[1].Value is "B" or "b"
            ? Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[2].Value)) : Imprimable(m.Groups[2].Value.Replace('_', ' ')), RegexOptions.IgnoreCase);
        var entetes = Mots(Regex.Replace(texte[..coupure], @"\n[ \t]+", ""));
        var corps = texte[(coupure + 2)..];
        return new(entetes, entetes.Contains("base64", StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(corps, @"\s", "")))
            : entetes.Contains("quoted-printable", StringComparison.OrdinalIgnoreCase) ? Imprimable(corps.Replace("=\n", "", StringComparison.Ordinal)) : corps);
    }

    private static string Imprimable(string texte)
    {
        var octets = new List<byte>();
        for (var i = 0; i < texte.Length; i++)
            if (texte[i] == '=' && i + 2 < texte.Length && Uri.IsHexDigit(texte[i + 1]) && Uri.IsHexDigit(texte[i + 2])) { octets.Add(Convert.ToByte(texte.Substring(i + 1, 2), 16)); i += 2; }
            else octets.AddRange(Encoding.UTF8.GetBytes(texte[i].ToString()));
        return Encoding.UTF8.GetString([.. octets]);
    }

    // ---- Le banc ----

    internal static async Task JouerAsync(Action<bool, string> exiger)
    {
        var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        await using var commune = await BaseJetable.CreerAsync("SortieCommune");
        await using var greffe = await BaseJetable.CreerAsync("SortieGreffe");
        (Base, Commune) = (greffe.Connexion, commune.Connexion);
        foreach (var b in new[] { Commune, Base }) await Migrateur.AppliquerAsync(b, Path.Combine(racine, "Base", "migrations"));
        await PreparerAsync(racine);
        var bancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        await Executer(Commune, "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES (@c, 'Greffe du banc', @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME())",
            ("@c", Greffe), ("@s", bancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        await RangerAsync(Pdf(301, 2), "pdf", Statuts);
        await RangerAsync(Pdf(302, 1), "pdf", Bilan);
        var lettre = int.Parse(await Valeur("INSERT INTO v2.DEMANDE_EDITION (DMNED_LIBELLE_DOCUMENT, DMNED_PHASE_TRAITEMENT, DMNED_NUM_DOCUMENT_EDITION) OUTPUT INSERTED.DMNED_ID_DMNED VALUES ('Lettre', 'E', @n)",
            ("@n", await RangerAsync(Pdf(303, 1), "pdf", null))), CultureInfo.InvariantCulture);
        var image = int.Parse(await Valeur("INSERT INTO v2.DEMANDE_EDITION (DMNED_LIBELLE_DOCUMENT, DMNED_PHASE_TRAITEMENT, DMNED_NUM_DOCUMENT_EDITION) OUTPUT INSERTED.DMNED_ID_DMNED VALUES ('Plan', 'E', @n)",
            ("@n", await RangerAsync("II*\0image"u8.ToArray(), "tif", null))), CultureInfo.InvariantCulture);
        PieceASortir statuts = new("Statuts", Numerisee: Statuts), bilan = new("Bilan", Numerisee: Bilan), courrier = new("Lettre", Edition: lettre), plan = new("Plan", Edition: image),
                     absente = new("Pas reprise", Numerisee: PasReprise);

        var dossier = Path.Combine(Path.GetTempPath(), "SortiePieces-" + Guid.NewGuid().ToString("N")[..8]);
        var (imprimantes, depot) = (Path.Combine(dossier, "imprimantes"), Path.Combine(dossier, "depot"));
        Directory.CreateDirectory(depot);
        try
        {
            var authentification = new SqlConnectionStringBuilder(bancs.ConnectionString);
            authentification.Remove("Data Source");
            await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
            {
                s.WebHost.UseTestServer();
                s.Logging.SetMinimumLevel(LogLevel.Critical);
                s.Configuration["ConnectionStrings:RigV3"] = Commune;
                s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
                s.Configuration["Impression:Dossier"] = imprimantes;
                s.Configuration["Courriels:Depot"] = depot;
                s.Configuration["EnvoiDocuments:Liens"] = Path.Combine(dossier, "liens");
            });
            await app.StartAsync();
            HttpClient Client(string compte) { var h = app.GetTestClient(); h.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte); return h; }
            using var agent = Client(Agent);
            using var lecteur = Client(Lecteur);
            static string Route(string route) => RoutesEcransMain.Pour(route, Greffe);
            async Task<(HttpStatusCode Code, ResultatGeste R)> Poster<T>(string route, T corps, HttpClient? qui = null)
            {
                var reponse = await (qui ?? agent).PostAsJsonAsync(Route(route), corps, Json);
                var texte = await reponse.Content.ReadAsStringAsync();
                try { return (reponse.StatusCode, JsonSerializer.Deserialize<ResultatGeste>(texte, Json) ?? new(false, texte)); }
                catch (JsonException) { return (reponse.StatusCode, new(false, texte)); }
            }
            string[] Feuilles() => Directory.Exists(imprimantes) ? [.. Directory.GetFiles(imprimantes, "*.pdf", SearchOption.AllDirectories)] : [];
            string[] Courriers() => Directory.Exists(depot) ? Directory.GetFiles(depot, "*.eml") : [];

            // ---- 1. Ce que la page propose.
            var choix = (await agent.GetFromJsonAsync<ChoixSortiePieces>(Route(RoutesSortiePieces.Choix), Json))!;
            exiger(choix.Imprimantes.SequenceEqual(["Guichet", "Production"]), $"les imprimantes du greffe : ni « BROUILLON », ni celle d'Amitel, ni celle qui ne mène nulle part (lu : {string.Join(", ", choix.Imprimantes)})");
            exiger(choix.Modeles.Select(m => m.Type).Order().SequenceEqual(["HTML", "PIECE", "VARIABLES", "VARIABLES_HTML"]), $"les modèles du greffe : ni celui d'Amitel, ni celui que la messagerie n'a pas (lu : {string.Join(", ", choix.Modeles.Select(m => m.Type))})");
            exiger(choix.Modeles.First(m => m.Type == "PIECE") is { Html: false, Sujet: "Votre pièce", Corps: "Bonjour,\nvoici votre pièce." }
                   && choix.Modeles.First(m => m.Type == "HTML") is { Html: true } h && h.Corps.Contains("Maître", StringComparison.Ordinal) && !h.Corps.Contains('<'),
                "le texte d'un modèle se lit : ses sauts de ligne, sans balise ni place des liens");

            // Aucune feuille ne sort d'ici : le serveur du banc écrit des fichiers, et la page le sait avant d'imprimer.
            exiger(choix.ImpressionSimulee && app.Services.GetRequiredService<IImprimantePhysique>() is ImprimanteFichier, "l'impression est simulée, et la page le sait");

            // ---- 2. Imprimer une pièce numérisée, deux exemplaires.
            var avant = await Empreinte(Statuts);
            var (code, r) = await Poster(RoutesSortiePieces.Imprimer, new ImpressionPieces("Statuts (2022B00004)", [statuts], "Production", 2));
            var feuilles = Feuilles();
            exiger(code == HttpStatusCode.OK && r is { Fait: true, Avertissement: false } && feuilles.Length == 1 && feuilles[0].Contains("COPIEUR-RCS", StringComparison.Ordinal)
                   && Largeurs(feuilles[0]).SequenceEqual([301, 301, 301, 301]), $"une pièce numérisée de deux pages, en deux exemplaires, sort sur l'imprimante physique de « Production » ({r.Message})");
            exiger(await Valeur("SELECT CONCAT(DMND_CODE_PROSS, '|', DMND_ETAT_DEMANDE, '|', DMND_NOM) FROM v2.DEMANDE") == "VGED|V|Impression du document Statuts (2022B00004)",
                "la demande de RIG v2 : VGED, validée, à son nom");
            exiger(await Valeur("SELECT CONCAT(DMNED_PHASE_TRAITEMENT, '|', DMNED_IMPRIMANTE, '|', DMNED_NOMBRE_EXEMPLAIRE, '|', DMNED_TYPE_GENERATION) FROM v2.DEMANDE_EDITION WHERE DMNED_LIBELLE_DOCUMENT = 'Statuts'") == "E|Production|2|EMISSION_SIMPLE"
                   && await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION WHERE e.DMNED_LIBELLE_DOCUMENT = 'Statuts' AND g.GDRG_GUID_VIDIGED IS NULL") == "1"
                   && await Empreinte(Statuts) == avant, "son édition est émise et a SA copie du fichier : la pièce d'origine n'est ni partagée ni touchée");

            // ---- 3. Plusieurs pièces : un seul envoi, dans l'ordre ; ce qui manque se dit.
            (code, r) = await Poster(RoutesSortiePieces.Imprimer, new ImpressionPieces("Pièces (2022B00004)", [bilan, absente, courrier, plan], "Guichet"));
            var nouvelles = Feuilles().Except(feuilles).ToArray();
            exiger(code == HttpStatusCode.OK && r.Avertissement && nouvelles.Length == 1 && Largeurs(nouvelles[0]).SequenceEqual([302, 303]) && r.Message.Contains("« Pas reprise »", StringComparison.Ordinal) && r.Message.Contains("« Plan »", StringComparison.Ordinal),
                $"deux pièces en un seul envoi, dans l'ordre ; les deux qui n'ont pas de PDF sont nommées ({r.Message})");

            // ---- 4. Un refus n'écrit rien et n'imprime rien.
            var etat = await Etat();
            var tirages = Feuilles().Length;
            foreach (var (quoi, d) in new (string, ImpressionPieces)[]
            {
                ("imprimante inconnue", new("x", [bilan], "Fantôme")), ("« Brouillon »", new("x", [bilan], "Brouillon")), ("imprimante d'Amitel", new("x", [bilan], "Amitel")),
                ("imprimante qui ne mène nulle part", new("x", [bilan], "Sans port")), ("aucune imprimante", new("x", [bilan], "")), ("zéro exemplaire", new("x", [bilan], "Guichet", 0)),
                ("aucune pièce lisible", new("x", [absente], "Guichet")), ("aucune pièce", new("x", [], "Guichet")),
            })
            {
                (code, r) = await Poster(RoutesSortiePieces.Imprimer, d);
                exiger(code == HttpStatusCode.UnprocessableEntity && !r.Fait && r.Message.Length > 10 && await Etat() == etat && Feuilles().Length == tirages, $"imprimer, {quoi} : refusé, rien d'écrit ni d'imprimé ({r.Message})");
            }

            // ---- 5. Envoyer deux pièces à deux destinataires : un courriel chacun, les deux pièces dedans.
            (code, r) = await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Pièces (2022B00004)", [statuts, courrier], "maitre@etude.example ; client@societe.example", "PIECE", "Vos deux pièces", "Bonjour,\nles voici."));
            var recus = Courriers().Select(Lire).OrderBy(c => c.Receveur, StringComparer.Ordinal).ToArray();
            exiger(code == HttpStatusCode.OK && r is { Fait: true, Avertissement: false } && recus.Select(c => c.Receveur).SequenceEqual(["client@societe.example", "maitre@etude.example"]), $"un courriel par destinataire ({r.Message})");
            exiger(recus.Length == 2 && recus.All(c => c.Pieces.SequenceEqual([301, 301, 303])), $"chacun porte les deux pièces (lu : {string.Join(" / ", recus.Select(c => string.Join(",", c.Pieces)))})");
            exiger(recus.Length == 2 && recus.All(c => c.Objet == "Vos deux pièces" && c.Corps.Contains("Bonjour,<br/>les voici.", StringComparison.Ordinal)), $"l'objet et le texte de l'agent (lu : {recus.FirstOrDefault()?.Objet})");
            exiger(await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_DATE_ENVOI IS NOT NULL AND DMEEE_ERREUR IS NULL") == "4"
                   && await Valeur("SELECT TOP (1) DMND_NOM FROM v2.DEMANDE ORDER BY DMND_ID_DMND DESC") == "Envoi par courriel d'un dépôt : Pièces (2022B00004)"
                   && await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ENVOI_PAR_MAIL = 1") == "0", "la file de RIG v2 : une édition par pièce et par destinataire, toutes parties");

            // ---- 6. Sans objet ni texte : ceux du modèle ; un modèle mis en forme garde le sien.
            var deja = Courriers();
            await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Bilan (2022B00004)", [bilan], "a@b.example", "PIECE"));
            var modele = Lire(Courriers().Except(deja).Single());
            exiger(modele.Objet == "Votre pièce" && modele.Corps.Contains("voici votre pièce.", StringComparison.Ordinal) && modele.Pieces.SequenceEqual([302]), "rien de saisi : l'objet et le texte du modèle");
            deja = Courriers();
            await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Bilan (2022B00004)", [bilan], "a@b.example", "HTML", "Objet à moi", "texte ignoré"));
            modele = Lire(Courriers().Except(deja).Single());
            exiger(modele.Objet == "Objet à moi" && modele.Corps.Contains("<b>Maître</b>", StringComparison.Ordinal) && !modele.Corps.Contains("texte ignoré", StringComparison.Ordinal), "un modèle mis en forme garde son texte, l'objet se change");
            // Les variables d'un modèle sont remplies, comme RIG v2 (DemandeEdition.RemplirTagsModeleEmail) ; une variable sans valeur est retirée.
            deja = Courriers();
            await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Bilan (2022B00004)", [bilan], "a@b.example", "VARIABLES", Numero: "2022B00004", Nom: "DUPONT & FILS"));
            modele = Lire(Courriers().Except(deja).Single());
            exiger(modele.Objet == "Affaire 2022B00004 DUPONT & FILS" && modele.Corps.Contains($"{bilan.Libelle} de DUPONT &", StringComparison.Ordinal) && modele.Corps.Contains("Facture : ;", StringComparison.Ordinal)
                   && !modele.Corps.Contains("$$", StringComparison.Ordinal), $"les variables d'un modèle : le numéro, le nom, le document ; celle qui n'a pas de valeur est retirée (lu : {modele.Objet} / {modele.Corps})");
            deja = Courriers();
            await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Bilan (2022B00004)", [bilan], "a@b.example", "VARIABLES_HTML", Numero: "2022B00004", Nom: "DUPONT & FILS"));
            modele = Lire(Courriers().Except(deja).Single());
            exiger(modele.Corps.Contains("<b>DUPONT &amp; FILS</b>", StringComparison.Ordinal), "dans un modèle mis en forme aussi, sans rien y casser");

            // ---- 7. Un refus n'écrit rien et n'envoie rien.
            etat = await Etat();
            var partis = Courriers().Length;
            foreach (var (quoi, d) in new (string, EnvoiPieces)[]
            {
                ("adresse mal formée", new("x", [bilan], "bon@etude.example; jean.dupont@@etude", "PIECE")), ("ni adresse ni liste de diffusion", new("x", [bilan], "MANDATAIRES", "PIECE")),
                ("aucun destinataire", new("x", [bilan], " ; ", "PIECE")), ("aucun modèle", new("x", [bilan], "a@b.example", "")), ("modèle inconnu", new("x", [bilan], "a@b.example", "INCONNU")),
                ("objet trop long", new("x", [bilan], "a@b.example", "PIECE", new string('o', 201))), ("texte trop long", new("x", [bilan], "a@b.example", "PIECE", "", new string('t', 4001))),
                ("aucune pièce lisible", new("x", [absente], "a@b.example", "PIECE")),
            })
            {
                (code, r) = await Poster(RoutesSortiePieces.Envoyer, d);
                exiger(code == HttpStatusCode.UnprocessableEntity && !r.Fait && r.Message.Length > 10 && await Etat() == etat && Courriers().Length == partis, $"envoyer, {quoi} : refusé, rien d'écrit ni d'envoyé ({r.Message})");
            }

            // ---- 8. Sans la fonction de RIG v2, rien ; l'agent du registre n'a pas celle des affaires du tribunal.
            foreach (var (qui, client, affaire) in new[] { ("un agent sans fonction", lecteur, false), ("l'agent du registre, sur une affaire du tribunal", agent, true) })
            {
                var lecture = await client.GetAsync(Route(RoutesSortiePieces.Choix) + "?affaire=" + (affaire ? "true" : "false"));
                var (c1, _) = await Poster(RoutesSortiePieces.Imprimer, new ImpressionPieces("x", [bilan], "Guichet", 1, affaire), client);
                var (c2, _) = await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("x", [bilan], "a@b.example", "PIECE", Affaire: affaire), client);
                exiger(lecture.StatusCode == HttpStatusCode.Forbidden && c1 == HttpStatusCode.Forbidden && c2 == HttpStatusCode.Forbidden && await Etat() == etat && Courriers().Length == partis && Feuilles().Length == tirages,
                    $"{qui} : ni choix, ni impression, ni envoi");
            }

            // ---- 9. Les courriels en panne : dit comme non parti, gardé en erreur.
            Directory.Move(depot, depot + "-avant");
            File.WriteAllText(depot, "la boîte de dépôt est un fichier");
            (code, r) = await Poster(RoutesSortiePieces.Envoyer, new EnvoiPieces("Bilan (2022B00004)", [bilan], "panne@etude.example", "PIECE"));
            exiger(code == HttpStatusCode.OK && r.Avertissement && r.Message.StartsWith("Non parti : panne@etude.example", StringComparison.Ordinal) && !r.Message.Contains("est partie", StringComparison.Ordinal)
                   && await Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_TO = 'panne@etude.example' AND DMEEE_ERREUR IS NOT NULL AND DMEEE_DATE_ENVOI IS NULL") == "1",
                $"le canal en panne : « non parti », gardé en erreur pour être relancé ({r.Message})");
        }
        finally { if (Directory.Exists(dossier)) Directory.Delete(dossier, recursive: true); }
    }
}
