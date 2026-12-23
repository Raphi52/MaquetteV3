using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ModelesCourriersCheck;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;

// Banc de l'ecran « Modèles de courriers » (conv-3072, 22/12/2026) : modifier les courriers du greffe dans l'application, sans Word.
//   1. Le texte d'un modele (Couper, Paragraphes, Cle, Habiller, ReperesEntiers, EnAnsi) : sans base.
//   2. Le vrai serveur en memoire, sur des bases JETABLES (docker compose up -d) et trois modeles inventes : ouvrir, remplir, enregistrer une version, la
//      retablir, changer un passage commun dans les autres modeles, et les refus (droit, version depassee, passage casse, courrier vide ou inchange) ; creer
//      un courrier (page a l'en-tete du greffe, page blanche, copie), le remplir avec un dossier du registre, le modifier, le retirer.
//   3. Les vrais modeles de la copie de dev, en lecture seule (VraisModeles.cs).
// Tout refus a son jumeau accepte.

const string Greffe = "3801";
const string Redacteur = "banc.redacteur";
const string Collegue = "banc.collegue";
const string Lecteur = "banc.lecteur";
const string Relance = "BANC_RELANCE";
const string Rappel = "BANC_RAPPEL";
const string Autre = "BANC_AUTRE";

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
Console.OutputEncoding = Encoding.UTF8;
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK     " : "ECHEC  ") + quoi);
    if (!ok) echecs.Add(quoi);
}

// ------------------------------------------------------------------ les modeles du banc : la forme exacte de ceux de Word, des noms inventes

const string Politesse = "Veuillez agréer, Madame, Monsieur, l’expression de nos salutations distinguées.";
static string Page(string corps) => "<html><head><style><!-- @page WordSection1 {size:595.3pt 841.9pt; margin:70.85pt 70.85pt 70.85pt 70.85pt;} p.MsoNormal {margin:0cm; "
    + "font-size:12.0pt; font-family:\"Times New Roman\",serif;} --></style></head> <body lang=FR style='tab-interval:35.4pt'> <div class=WordSection1> " + corps + " </div> </body> </html>";

var corpsRelance = Page("<p class=MsoNormal>(VilleMin), le (Date)</p> "
    + "<p class=MsoNormal><b>{~ société ~{¤ identité ¤[DENO]¤}~}</b></p> "
    + "<p class=MsoNormal>{~ exercices ~{¤ exercice ¤Exercice clos le [CLOTURE]<br>¤}~}</p> "
    + $"<p class=MsoNormal><span style='font-size:11.0pt'>{Politesse}</span></p> "
    + "<p class=MsoNormal>%%SCEAU%%<img src=\"maquette_fichiers/image001.gif\"></p>");
// Le meme passage dans une autre police, coupe autrement, a l'apostrophe droite : c'est le meme pour l'agent.
var corpsRappel = Page("<p class=MsoNormal>Rappel des pièces à fournir au greffe avant l’audience.</p> "
    + "<p class=MsoNormal><b><span style='font-size:9.0pt;font-family:\"Arial\",sans-serif'>Veuillez  agréer, Madame, Monsieur, l'expression de nos\r\nsalutations distinguées.</span></b></p>");
var corpsAutre = Page("<p class=MsoNormal>Un courrier sans rien de commun avec les deux autres modèles du banc.</p>");
var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

static byte[] Archive(params (string Nom, byte[] Octets)[] entrees)
{
    using var m = new MemoryStream();
    using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
        foreach (var (nom, octets) in entrees)
        {
            using var s = zip.CreateEntry(nom).Open();
            s.Write(octets);
        }
    return m.ToArray();
}
byte[] Modele(string texte, string? entete = null) => Archive([("maquette.html", [1]), ("maquette.ht2", MoteurModelesHtml.Ansi.GetBytes(texte)),
    ("maquette_fichiers/image001.gif", gif), .. entete is null ? Array.Empty<(string, byte[])>() : [("maquette_fichiers/header.ht2", MoteurModelesHtml.Ansi.GetBytes(entete)), ("maquette_fichiers/header.html", [1])]]);

// ================================================================== 1. LE TEXTE D'UN MODELE
Console.WriteLine("--- Le texte d'un modele");
{
    var c = ModelesCourriers.Couper(corpsRelance);
    Exiger(c.Avant + c.Corps + c.Apres == corpsRelance && c.Corps.TrimStart().StartsWith("<div", StringComparison.Ordinal) && c.Apres.StartsWith("</body>", StringComparison.Ordinal),
        "un modele se coupe autour de son corps et se recolle a l'identique");
    Exiger(ModelesCourriers.Paragraphes("<p>a<!--<p>vml</p>--></p><P class=x>b<p>c</p><pre>d</pre>") is [{ Debut: 3 }, _, _],
        "un paragraphe dans un commentaire de Word n'en est pas un ; un paragraphe non ferme s'arrete au suivant ; <pre> n'est pas <p>");
    var (cleA, cleB) = (ModelesCourriers.Cle($"<span>{Politesse}</span>"), ModelesCourriers.Cle("<b>Veuillez  agréer, Madame,\r\nMonsieur, l'expression&nbsp;de nos <br>salutations distinguées.</b>"));
    Exiger(cleA is not null && cleA == cleB, "le meme passage se reconnait malgre sa police, ses blancs et ses apostrophes");
    Exiger(ModelesCourriers.Cle("<p>Madame, Monsieur,</p>") is null && ModelesCourriers.Cle("{~ x ~{¤ y ¤[UN_CHAMP_AU_NOM_TRES_LONG_QUI_NE_COMPTE_PAS]¤}~}") is null,
        "une formule trop courte ou un champ seul n'est pas un passage commun");
    var habit = ModelesCourriers.Habiller("<b><span style='font-family:Arial'>Ancien passage</span></b>", "<span style='font-size:11.0pt'>Nouveau <i>passage</i></span>");
    Exiger(habit == "<span style='font-family:Arial'>Nouveau <i>passage</i></span>", $"un passage change ailleurs garde la police de sa lettre et la mise en forme de l'agent ({habit})");
    Exiger(ModelesCourriers.ReperesEntiers("{~ a ~{¤ b ¤[c]¤}~}") && !ModelesCourriers.ReperesEntiers("{~ a ~{¤ b ¤[c]~}") && !ModelesCourriers.ReperesEntiers("[c]¤}~}"),
        "un passage repete sans son debut ou sans sa fin se voit");
    Exiger(ModelesCourriers.EnAnsi("1500 € l’été → 👍") == "1500 € l’été &#8594; &#128077;", "un caractere hors de l'encodage des modeles devient son entite");
    // La casse et les blancs d'un champ (LOT2_IP_PV_OPPO, « [adresse] » pour « Adresse », 23/12/2026) : lus quand RIG v2 imprime le modele avec Word, a la lettre pres sinon.
    var donnees = new System.Xml.XmlDocument();
    donnees.LoadXml("<E><ETAPE LIBELLE='Partie'><OPERATION LIBELLE='Partie'><ULT LIBELLE='Adresse' VALEUR='1 rue du Banc'/><ULT LIBELLE='nom' VALEUR='BANC'/></OPERATION></ETAPE></E>");
    const string Champs = "{~ Partie ~{¤ Partie ¤[nom], [adresse], [ A_dresse ], [inconnu]¤}~}";
    var (strict, souple) = (MoteurModelesHtml.Fusionner(Champs, donnees), MoteurModelesHtml.Fusionner(Champs, donnees, souple: true));
    Exiger(strict == "BANC, , , " && souple == "BANC, 1 rue du Banc, 1 rue du Banc, ",
        $"un champ ecrit autrement que la donnee s'imprime dans un modele que RIG v2 imprime avec Word, reste vide sinon ; un champ inconnu reste vide (« {strict} » ; « {souple} »)");
}

// ================================================================== 2. LE SERVEUR, SUR DES BASES JETABLES
Console.WriteLine();
Console.WriteLine("--- Enregistrer, retablir, changer un passage commun");
await using (var commune = await BaseJetable.CreerAsync("ModelesCourriersCheck"))
await using (var v3 = await BaseJetable.CreerAsync("MCV3"))
{
    var migrations = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Base/migrations"));
    foreach (var b in new[] { commune, v3 }) await Migrateur.AppliquerAsync(b.Connexion, migrations);

    async Task Executer(string chaine, string sql, params (string Nom, object Valeur)[] parametres)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in parametres) cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync();
    }
    async Task<T> Valeur<T>(string sql)
    {
        await using var cn = new SqlConnection(v3.Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    var bancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
    var instance = bancs.DataSource;
    bancs.Remove("Data Source");
    await Executer(commune.Connexion, "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, N'Greffe du banc', @s, N'RIG_BANC', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());", ("@c", Greffe), ("@s", instance), ("@v3", v3.Nom));
    // Trois agents : deux portent la fonction MAQUETTE, le lecteur non.
    await Executer(v3.Connexion, """
        INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'GREF', N'Greffe');
        INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc : rédige'), ('BANC_LECTURE', 'Banc : lit');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel)
        SELECT v.Compte, v.Nom, 'Agent', v.Abrege, 'M.', @g, s.Id, 0, 0
        FROM (VALUES ('banc.redacteur', 'REDACTEUR', 'BRED'), ('banc.collegue', 'COLLEGUE', 'BCOL'), ('banc.lecteur', 'LECTEUR', 'BLEC')) v (Compte, Nom, Abrege) CROSS JOIN soc.Service s;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = 'banc.lecteur' THEN 'BANC_LECTURE' ELSE 'BANC' END FROM soc.Compte;
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'MAQUETTE') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('MAQUETTE', 'Modification des maquettes', 'DLL');
        INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'MAQUETTE');
        INSERT INTO ref.TypeGreffe (Code, NomGreffeMinuscule, NomGreffeMajuscule, NomTribunalMinuscule, NomTribunalMajuscule)
        VALUES ('BANC', N'Greffe du Tribunal', N'GREFFE DU TRIBUNAL', N'Tribunal', N'TRIBUNAL');
        INSERT INTO ref.Greffe (Code, TypeGreffe) VALUES (@g, 'BANC');
        INSERT INTO ref.InformationGreffe (CodeGreffe) VALUES (@g);
        """, ("@g", Greffe));
    // Les tables copiees telles quelles de RIG v2 : les seules colonnes que le moteur lit.
    await Executer(v3.Connexion, "IF SCHEMA_ID(N'v2') IS NULL EXEC (N'CREATE SCHEMA v2');");
    await Executer(v3.Connexion, """
        CREATE TABLE v2.GED_RIG (GDRG_NUM_DOCUMENT varchar(40) NOT NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_FICHIER varbinary(max) NULL);
        CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL, MQTT_TYPE_MAQUETTE varchar(20) NULL, MQTT_LIBELLE varchar(100) NULL, MQTT_NUM_DOCUMENT varchar(40) NULL,
            MQTT_USE_DOCX bit NOT NULL DEFAULT 0);
        CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL, DMND_NUM_DEMANDE varchar(20) NULL, DMND_INTERROMPU nvarchar(max) NULL);
        CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL, DMNED_ID_DMND int NULL, DMNED_CODE_MAQUETTE varchar(40) NULL, DMNED_CODE_PROCESSUS varchar(40) NULL,
            DMNED_CODE_ENTITE_SOURCE varchar(40) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL, DMNED_PARAMETRE_GENERATION nvarchar(max) NULL,
            DMNED_DESIGNATION_DESTINATAIRE varchar(200) NULL, DMNED_BLOC_ADRESSE_DESTINATAIRE nvarchar(max) NULL, DMNED_REFERENCE_DESTINATAIRE varchar(200) NULL,
            DMNED_LIBELLE_DOCUMENT varchar(200) NULL, DMNED_DATE_CREATION datetime NOT NULL, DMNED_DATE_PRE_GENERATION datetime NULL, DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL,
            DMNED_NUM_DOCUMENT_FLUX varchar(40) NULL, DMNED_TYPE_GENERATION varchar(20) NULL, DMNED_NUM_GROUPE varchar(40) NULL);
        CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(80) NULL, PRMED_NOM_MAJ varchar(80) NULL, PRMED_DE_NOM_MIN varchar(80) NULL, PRMED_DE_NOM_MAJ varchar(80) NULL,
            PRMED_VILLE_MIN varchar(80) NULL, PRMED_VILLE_MAJ varchar(80) NULL, PRMED_DE_VILLE_MIN varchar(80) NULL, PRMED_DE_VILLE_MAJ varchar(80) NULL,
            PRMED_ABREGE_MIN varchar(80) NULL, PRMED_ABREGE_MAJ varchar(80) NULL, PRMED_ADRESSE_MIN varchar(200) NULL, PRMED_ADRESSE_MAJ varchar(200) NULL,
            PRMED_TELEPHONE varchar(40) NULL, PRMED_TELECOPIE varchar(40) NULL);
        INSERT INTO v2.PARAM_EDITIONS (PRMED_VILLE_MIN, PRMED_VILLE_MAJ) VALUES ('Villebanc', 'VILLEBANC');
        CREATE TABLE v2.ELEMENT_FUSION (ELMFS_ID_ELMFS int NOT NULL, ELMFS_REFERENCE varchar(40) NOT NULL, ELMFS_VERSION varchar(20) NULL, ELMFS_PAR_DEFAUT bit NULL, ELMFS_NUM_DOCUMENT varchar(40) NULL);
        INSERT INTO v2.MAQUETTE (MQTT_CODE_MAQUETTE, MQTT_TYPE_MAQUETTE, MQTT_LIBELLE, MQTT_NUM_DOCUMENT) VALUES ('BANC_RELANCE', 'RIG', 'Relance du banc', 'D1'), ('BANC_RAPPEL', 'RIG', 'Rappel du banc', 'D2'), ('BANC_AUTRE', 'RIG', 'Autre courrier', 'D3'),
            ('BANC_ILLISIBLE', 'RIG', 'Modèle sans texte', 'D4'), ('BANC_WORD', 'WORD', 'Pas un modèle RIG', 'D1');
        INSERT INTO v2.GED_RIG VALUES ('D1', 'maquette.html', @m1), ('D2', 'maquette.html', @m2), ('D3', 'maquette.html', @m3), ('D4', 'maquette.doc', 0x0102), ('SC', 'sceau.gif', @gif), ('FX', 'flux.xml', @flux);
        INSERT INTO v2.ELEMENT_FUSION VALUES (1, 'SCEAU', '', 1, 'SC');
        -- Un dossier du registre, pour remplir un courrier cree dans l'application.
        CREATE TABLE v2.FACTURE (FACTU_NUM_DEMANDE varchar(20) NULL, FACTU_NUMERO_FACTURE varchar(20) NULL);
        CREATE TABLE v2.INSCRIT_PM (INSPM_ID_INSPM int NOT NULL, INSPM_ID_DSRCS int NULL, INSPM_DENOMINATION_USAGE varchar(200) NULL, INSPM_FORME_JURIDIQUE_UTI varchar(10) NULL);
        CREATE TABLE v2.INSCRIT_PP (INSPP_ID_INSPP int NOT NULL, INSPP_ID_DSRCS int NULL, INSPP_PATRONYME varchar(80) NULL, INSPP_PRENOMS_ETAT_CIVIL varchar(80) NULL, INSPP_CIVILITE varchar(8) NULL);
        CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL, ETBLS_ID_DSRCS int NULL, ETBLS_ID_ADRBS int NULL, ETBLS_TYPE_ADRESSE varchar(8) NULL, ETBLS_SUPPRIME bit NOT NULL);
        INSERT INTO v2.DEMANDE VALUES (10, 'D2612200001', NULL);
        INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_CODE_MAQUETTE, DMNED_CODE_PROCESSUS, DMNED_DESIGNATION_DESTINATAIRE, DMNED_DATE_CREATION, DMNED_DATE_PRE_GENERATION,
            DMNED_NUM_DOCUMENT_FLUX, DMNED_TYPE_GENERATION)
        VALUES (100, 10, 'BANC_RELANCE', 'BANC', 'FLEURS DU BANC', '2026-12-01T09:00:00', '2026-12-02T09:00:00', 'FX', 'FUSION_RIG'),
               (101, 10, 'BANC_RAPPEL', 'BANC', 'FLEURS DU BANC', '2026-12-01T09:00:00', NULL, NULL, 'FUSION_RIG');
        """, ("@m1", Modele(corpsRelance, "<html><body><div id=h1><p>EN-TETE (VilleMaj)</p></div></body></html>")), ("@m2", Modele(corpsRappel)), ("@m3", Modele(corpsAutre)), ("@gif", gif),
        ("@flux", Encoding.UTF8.GetBytes("""
            <EDITION><ETAPE LIBELLE="société"><OPERATION LIBELLE="identité"><ULT LIBELLE="DENO" VALEUR="FLEURS DU BANC"/></OPERATION></ETAPE>
            <ETAPE LIBELLE="exercices"><OPERATION LIBELLE="exercice"><ULT LIBELLE="CLOTURE" VALEUR="31/12/2024"/></OPERATION>
            <OPERATION LIBELLE="exercice"><ULT LIBELLE="CLOTURE" VALEUR="31/12/2025"/></OPERATION></ETAPE></EDITION>
            """)));

    await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
    {
        s.WebHost.UseTestServer();
        s.Logging.SetMinimumLevel(LogLevel.Error);
        s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = bancs.ConnectionString;
    });
    await app.StartAsync();
    var http = app.GetTestClient();
    async Task<(HttpStatusCode Code, T? Corps, string Motif)> Appeler<T>(HttpMethod verbe, string adresse, string compte, object? corps = null)
    {
        using var d = new HttpRequestMessage(verbe, adresse);
        d.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
        if (corps is not null) d.Content = JsonContent.Create(corps, options: json);
        using var r = await http.SendAsync(d);
        var texte = await r.Content.ReadAsStringAsync();
        if (r.IsSuccessStatusCode) return (r.StatusCode, JsonSerializer.Deserialize<T>(texte, json), "");
        string motif;
        try { motif = JsonSerializer.Deserialize<RefusGreffe>(texte, json)?.Motif ?? texte; }
        catch (JsonException) { motif = texte; }
        return (r.StatusCode, default, motif);
    }
    async Task<ModeleDeCourrier> Ouvrir(string code, string compte = Redacteur, int? version = null)
        => (await Appeler<ModeleDeCourrier>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modele, Greffe, code, version), compte)).Corps
           ?? throw new InvalidOperationException($"{code} ne s'ouvre pas");
    Task<(HttpStatusCode Code, VersionEnregistree? Corps, string Motif)> Enregistrer(string compte, SaisieVersionModele s)
        => Appeler<VersionEnregistree>(HttpMethod.Post, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Versions, Greffe), compte, s);
    async Task<LettreRemplie> Remplir(string code, string? corps, params string[] dossiers)
        => (await Appeler<LettreRemplie[]>(HttpMethod.Post, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Remplissage, Greffe), Lecteur, new DemandeRemplissage(code, corps, dossiers))).Corps![0];
    async Task<string> Fabrique(string code)
    {
        await using var cn = new SqlConnection(v3.Connexion);
        await cn.OpenAsync();
        return (await MoteurModelesHtml.ModeleAsync(cn, code, CancellationToken.None))!.Corps;
    }
    int Versions() => Valeur<int>("SELECT COUNT(*) FROM edi.VersionModele").GetAwaiter().GetResult();

    // --- La liste, l'ouverture, le droit
    var liste = (await Appeler<ModeleCourrierResume[]>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modeles, Greffe), Lecteur)).Corps!;
    Exiger(liste.Length == 4 && liste[0].Editions == 1 && liste.All(m => m.Version == 1) && liste.All(m => m.Code != "BANC_WORD"), "la liste donne les modeles RIG du greffe, les plus demandes d'abord, a leur version 1");
    var m1 = await Ouvrir(Relance);
    Exiger(m1.Corps == ModelesCourriers.Couper(corpsRelance).Corps && m1.Styles.Contains("MsoNormal", StringComparison.Ordinal) && !m1.Styles.Contains("<!--", StringComparison.Ordinal),
        "un modele s'ouvre avec son texte exact et ses styles");
    Exiger(m1 is { Version: 1, Derniere: 1, PeutModifier: true } && m1.Images is [{ Nom: "image001.gif" }] && m1.Fusion is [{ Nom: "SCEAU" }] && m1.Dossiers is [{ Cle: "E100", Libelle: "FLEURS DU BANC" }],
        "avec ses images, le sceau du greffe et ses vrais dossiers");
    Exiger(!(await Ouvrir(Relance, Lecteur)).PeutModifier, "un agent sans la fonction MAQUETTE le lit sans pouvoir le modifier");
    Exiger((await Appeler<ModeleDeCourrier>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modele, Greffe, "BANC_ILLISIBLE"), Redacteur)) is { Code: HttpStatusCode.NotFound, Motif: var word } && word.Contains("document Word", StringComparison.Ordinal)
           && (await Appeler<ModeleDeCourrier>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modele, Greffe, Relance, 9), Redacteur)) is { Code: HttpStatusCode.NotFound, Motif: var absent }
           && absent.Contains("version 9", StringComparison.Ordinal), "un modele qui est un document Word, ou une version absente : refuses, avec leur motif");

    // --- Le remplissage
    var lettre = await Remplir(Relance, null, "E100");
    Exiger(lettre.Motif is null && lettre.Corps.Contains("Villebanc, le 02/12/2026", StringComparison.Ordinal) && lettre.Corps.Contains("FLEURS DU BANC", StringComparison.Ordinal),
        $"la lettre se remplit avec le dossier, a la date de ce courrier ({lettre.Motif})");
    Exiger(lettre.Corps.Contains("31/12/2024", StringComparison.Ordinal) && lettre.Corps.Contains("31/12/2025", StringComparison.Ordinal), "un passage repete sort une fois par exercice");
    Exiger(lettre.Entete?.Contains("EN-TETE VILLEBANC", StringComparison.Ordinal) == true && lettre.Images.Length == 1 && lettre.Champs.Any(c => c is { Ult: "DENO", Valeur: "FLEURS DU BANC" }),
        "avec son en-tete, le sceau pose et la liste des donnees du dossier");
    var essai = await Remplir(Relance, m1.Corps.Replace(Politesse, "Bien à vous, [DENO].", StringComparison.Ordinal), "E100");
    Exiger(essai.Corps.Contains("Bien à vous", StringComparison.Ordinal) && Versions() == 0, "l'essai d'un texte en cours n'enregistre rien");
    Exiger((await Remplir(Relance, null)).Corps.Contains("[DENO]", StringComparison.Ordinal), "sans dossier, les champs gardent leur nom");
    Exiger((await Remplir(Relance, null, "E101")).Motif is { Length: > 0 }, "le dossier d'un autre modele est refuse");

    // --- Les passages communs : le rang que l'ecran connait
    var passages = (await Appeler<PassageCommun[]>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Passages, Greffe, Relance), Redacteur)).Corps!;
    Exiger(passages is [{ Paragraphe: 3, Modeles: 1 }], $"la formule de politesse est reconnue dans l'autre modele ({JsonSerializer.Serialize(passages)})");

    // --- Les refus, chacun avec son motif, et rien d'ecrit
    const string Neuve = "Recevez, Madame, Monsieur, nos salutations les <b>meilleures</b> → merci.";
    var change = m1.Corps.Replace(Politesse, Neuve, StringComparison.Ordinal);
    SaisieVersionModele Saisie(string corps, int depart = 1, params PassageChange[] communs) => new(Relance, depart, corps, "1 paragraphe modifié", communs, "Modèles de courriers");
    async Task Refus(string quoi, HttpStatusCode attendu, string compte, SaisieVersionModele s)
    {
        var avant = Versions();
        var r = await Enregistrer(compte, s);
        Exiger(r.Code == attendu && r.Motif.Length > 0 && Versions() == avant, $"{quoi} : refuse ({(int)r.Code}, « {r.Motif} »), rien n'est ecrit");
    }
    await Refus("un agent sans la fonction MAQUETTE", HttpStatusCode.Forbidden, Lecteur, Saisie(change));
    await Refus("un passage rempli par le dossier qui a perdu sa fin", HttpStatusCode.BadRequest, Redacteur, Saisie(change.Replace("¤}~}</b>", "</b>", StringComparison.Ordinal)));
    await Refus("un courrier vide", HttpStatusCode.BadRequest, Redacteur, Saisie("  "));
    await Refus("un courrier inchange", HttpStatusCode.BadRequest, Redacteur, Saisie(m1.Corps));
    await Refus("un passage commun coupe en deux paragraphes", HttpStatusCode.BadRequest, Redacteur, Saisie(change, 1, new PassageChange(3, "un</p><p>deux")));

    // --- Une version dans ce courrier seulement
    var v2 = await Enregistrer(Redacteur, Saisie(change + "<script>alert(1)</script>"));
    Exiger(v2 is { Code: HttpStatusCode.Created, Corps: { Numero: 2, AutresModeles.Length: 0 } }, $"la version 2 s'enregistre ({(int)v2.Code} {v2.Motif})");
    var m2 = await Ouvrir(Relance);
    Exiger(m2 is { Version: 2, Derniere: 2, Versions: [{ Numero: 1, Auteur: "Modèle d'origine" }, { Numero: 2, Auteur: "Agent REDACTEUR", Le: not null }] }, "elle est la derniere, avec son auteur et sa date");
    Exiger(m2.Corps.Contains("salutations les <b>meilleures</b> &#8594; merci", StringComparison.Ordinal) && !m2.Corps.Contains("script", StringComparison.OrdinalIgnoreCase),
        "le texte est celui de l'agent, sans contenu actif, dans l'encodage des modeles");
    Exiger((await Fabrique(Relance)).Contains("salutations les <b>meilleures</b>", StringComparison.Ordinal) && (await Remplir(Relance, null, "E100")).Corps.Contains("meilleures", StringComparison.Ordinal),
        "la V3 fabrique desormais ce courrier avec la version 2");
    Exiger(await Valeur<int>("SELECT COUNT(*) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = 'D1' AND GDRG_FICHIER = (SELECT GDRG_FICHIER FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = 'D1')") == 1
           && (await Ouvrir(Relance, version: 1)).Corps == m1.Corps, "le modele repris de RIG v2 reste intact, en version 1");
    Exiger(await Fabrique(Rappel) == corpsRappel, "l'autre modele n'a pas bouge");
    Exiger(await Valeur<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'modele-courrier' AND IdObjet = 'BANC_RELANCE' AND Verbe = 'a modifie' AND Ecran = 'Modèles de courriers' AND Agent LIKE '%REDACTEUR%'") == 1,
        "le journal dit qui l'a modifie, et ou");

    // --- Deux agents en meme temps
    await Refus("un collegue parti de la version 1, depassee", HttpStatusCode.Conflict, Collegue, Saisie(change.Replace("merci", "à bientôt", StringComparison.Ordinal)));
    // --- Retablir : une version neuve au texte d'avant
    var v3e = await Enregistrer(Collegue, new SaisieVersionModele(Relance, 2, (await Ouvrir(Relance, Collegue, 1)).Corps, "version 1 rétablie", []));
    Exiger(v3e.Corps?.Numero == 3 && await Fabrique(Relance) == corpsRelance && Versions() == 2, "retablir la version 1 en fait la version 3 : au caractere pres le modele de RIG v2, sans rien effacer");

    // --- Le passage commun, dans tous les modeles qui le portent
    var partout = await Enregistrer(Redacteur, Saisie(change, 3, new PassageChange(3, $"<span style='font-size:11.0pt'>{Neuve}</span>")));
    Exiger(partout.Corps is { Numero: 4, AutresModeles: [Rappel] }, $"le passage commun se change aussi dans l'autre modele ({partout.Motif})");
    var rappel = await Fabrique(Rappel);
    Exiger(rappel == corpsRappel.Replace("<b><span style='font-size:9.0pt;font-family:\"Arial\",sans-serif'>Veuillez  agréer, Madame, Monsieur, l'expression de nos\r\nsalutations distinguées.</span></b>",
        "<span style='font-size:9.0pt;font-family:\"Arial\",sans-serif'>Recevez, Madame, Monsieur, nos salutations les <b>meilleures</b> &#8594; merci.</span>", StringComparison.Ordinal),
        "dans la police de CETTE lettre, et rien d'autre n'y change");
    Exiger((await Ouvrir(Rappel)).Versions is [_, { Numero: 2, Resume: var r2 }] && r2.Contains(Relance, StringComparison.Ordinal), "l'autre modele a sa propre version, qui dit d'ou vient le changement");
    Exiger(await Fabrique(Autre) == corpsAutre, "un modele qui ne porte pas ce passage ne bouge pas");
    Exiger((await Appeler<PassageCommun[]>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Passages, Greffe, Rappel), Redacteur)).Corps is [{ Paragraphe: 1, Modeles: 1 }],
        "le nouveau passage est a son tour reconnu comme commun");

    // --- Creer un courrier
    Console.WriteLine();
    Console.WriteLine("--- Creer un courrier");
    await Dossiers();
    Task<(HttpStatusCode Code, CourrierCree? Corps, string Motif)> Creer(string compte, string libelle, string entite, string? depuis = null, bool enTete = false)
        => Appeler<CourrierCree>(HttpMethod.Post, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Neufs, Greffe), compte, new SaisieCourrierNeuf(libelle, entite, depuis, enTete, "Modèles de courriers"));
    int Neufs() => Valeur<int>("SELECT COUNT(*) FROM edi.ModeleCourrier").GetAwaiter().GetResult();
    async Task RefusDeCreer(string quoi, HttpStatusCode attendu, string compte, string libelle, string entite, string? depuis = null)
    {
        var avant = Neufs();
        var r = await Creer(compte, libelle, entite, depuis);
        Exiger(r.Code == attendu && r.Motif.Length > 0 && Neufs() == avant, $"{quoi} : refuse ({(int)r.Code}, « {r.Motif} »), rien n'est cree");
    }
    await RefusDeCreer("un agent sans la fonction MAQUETTE", HttpStatusCode.Forbidden, Lecteur, "Rappel", RoutesCourriers.EntiteDossierRcs);
    await RefusDeCreer("un courrier sans nom", HttpStatusCode.BadRequest, Redacteur, "  ", RoutesCourriers.EntiteDossierRcs);
    await RefusDeCreer("un genre de dossier inconnu", HttpStatusCode.BadRequest, Redacteur, "Rappel", "FACTURE");
    await RefusDeCreer("la copie d'un modele absent", HttpStatusCode.NotFound, Redacteur, "Rappel", RoutesCourriers.EntiteDossierRcs, "BANC_ABSENT");

    var cree = await Creer(Redacteur, "Lettre d’envoi : pièces", RoutesCourriers.EntiteDossierRcs, enTete: true);
    Exiger(cree is { Code: HttpStatusCode.Created, Corps.Code: "V3_LETTRE_D_ENVOI_PIECES" }, $"une page a l'en-tete du greffe se cree ({(int)cree.Code} {cree.Corps?.Code} {cree.Motif})");
    var envoi = cree.Corps!.Code;
    Exiger((await Creer(Collegue, "Lettre d'envoi, pièces", RoutesCourriers.EntiteDossierRcs)).Corps?.Code == envoi + "_2", "un second courrier du meme nom a son propre code");
    var n1 = await Ouvrir(envoi);
    Exiger(n1 is { Version: 1, Derniere: 1, PeutModifier: true, Entite: RoutesCourriers.EntiteDossierRcs, Retire: false, Libelle: "Lettre d’envoi : pièces", Versions: [{ Auteur: "Agent REDACTEUR", Le: not null }] },
        "il s'ouvre a sa version 1, avec son nom, son auteur et son genre de dossier");
    Exiger(n1.Dossiers.Select(d => (d.Cle, d.Libelle, d.Demande)).SequenceEqual([("D71", "GARAGE DU BANC", "2025B00071"), ("D70", "SOCIÉTÉ DU BANC", "2024B00070")]), "et se propose de se remplir avec les derniers dossiers du registre");
    var rempli = await Remplir(envoi, null, "D70");
    Exiger(rempli.Motif is null && rempli.Corps.Contains("SOCIÉTÉ DU BANC", StringComparison.Ordinal) && rempli.Corps.Contains("Villebanc, le ", StringComparison.Ordinal) && rempli.Corps.Contains("%%LOGO%%", StringComparison.Ordinal),
        $"la lettre porte le destinataire du dossier et la ville du greffe ({rempli.Motif})");
    Exiger(rempli.Champs.Any(x => x is { Operation: "dossier RCS", Ult: "NumGestion", Valeur: "2024B00070" }) && rempli.Champs.Any(x => x is { Operation: "dossier RCS", Ult: "NumSIREN", Valeur: "552 100 554" }),
        "les donnees du dossier sont la, pretes a etre posees");
    var champ = await Remplir(envoi, n1.Corps.Replace("Votre texte", "Dossier {~ enteteEditionRcs ~{¤ dossier RCS ¤[NumGestion] ([DenoDossier])¤}~}.", StringComparison.Ordinal), "D71");
    Exiger(champ.Corps.Contains("Dossier 2025B00071 (GARAGE DU BANC).", StringComparison.Ordinal), "un champ pose dans le texte se remplit avec un autre dossier");
    async Task<string> Chercher(string code, string texte)
        => string.Join(",", ((await Appeler<DossierCourrier[]>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Dossiers, Greffe, code) + "&recherche=" + Uri.EscapeDataString(texte), Lecteur)).Corps ?? []).Select(d => d.Cle));
    Exiger(await Chercher(envoi, "2024B0007") == "D70" && await Chercher(envoi, "garage") == "D71" && await Chercher(envoi, "%") == "" && await Chercher(Autre, "garage") == "",
        "un dossier se cherche par son numero ou son nom ; un modele repris n'en propose pas");
    Exiger((await Remplir(envoi, null, "D999")).Motif is { Length: > 0 } && (await Remplir(Autre, null, "D70")).Motif is { Length: > 0 }, "un dossier absent, ou un dossier pour un modele repris : refuses");

    // --- Il se modifie comme les autres
    var n2 = await Enregistrer(Redacteur, new SaisieVersionModele(envoi, 1, n1.Corps.Replace("Votre texte", Politesse, StringComparison.Ordinal), "1 paragraphe modifié", []));
    Exiger(n2.Corps?.Numero == 2 && (await Fabrique(envoi)).Contains(Politesse, StringComparison.Ordinal) && (await Ouvrir(envoi, version: 1)).Corps == n1.Corps, $"il s'enregistre en version 2, et sa version 1 reste ({n2.Motif})");

    // --- La copie : le texte de la derniere version, l'en-tete et les images du modele d'origine
    var copie = (await Creer(Redacteur, "Relance adoucie", RoutesCourriers.EntiteDossierRcs, Relance)).Corps!.Code;
    var m3 = await Ouvrir(copie);
    Exiger(m3.Corps == (await Ouvrir(Relance)).Corps && m3.Images is [{ Nom: "image001.gif" }] && m3.Versions[0].Resume.Contains(Relance, StringComparison.Ordinal), "une copie part de la derniere version du modele, avec ses images");
    var deuxieme = (await Creer(Redacteur, "Relance bis", RoutesCourriers.EntiteDossierRcs, copie)).Corps!.Code;
    Exiger((await Remplir(deuxieme, null, "D70")).Entete?.Contains("EN-TETE VILLEBANC", StringComparison.Ordinal) == true, "la copie d'une copie garde l'en-tete du modele d'origine");
    await Enregistrer(Redacteur, new SaisieVersionModele(copie, 1, m3.Corps.Replace("Exercice clos", "Comptes clos", StringComparison.Ordinal), "", []));
    Exiger((await Fabrique(Relance)).Contains("Exercice clos", StringComparison.Ordinal) && !(await Fabrique(deuxieme)).Contains("Comptes clos", StringComparison.Ordinal), "modifier la copie ne touche ni le modele, ni les autres copies");
    Exiger(await Valeur<int>("SELECT COUNT(*) FROM v2.MAQUETTE") == 5, "rien n'est ecrit dans les tables de RIG v2");

    // --- La liste, le retrait
    async Task<ModeleCourrierResume[]> Liste() => (await Appeler<ModeleCourrierResume[]>(HttpMethod.Get, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modeles, Greffe), Lecteur)).Corps!;
    var l1 = await Liste();
    Exiger(l1.Length == 8 && l1.Take(4).All(m => m.Entite == RoutesCourriers.EntiteDossierRcs) && l1.Skip(4).All(m => m.Entite is null) && l1.Single(m => m.Code == envoi).Version == 2, "les courriers crees sont en tete de la liste");
    Task<(HttpStatusCode Code, CourrierCree? Corps, string Motif)> Retirer(string compte, string code, bool retire)
        => Appeler<CourrierCree>(HttpMethod.Post, RoutesModelesCourriers.Pour(RoutesModelesCourriers.Retrait, Greffe), compte, new SaisieRetraitCourrier(code, retire));
    Exiger((await Retirer(Lecteur, envoi, true)).Code == HttpStatusCode.Forbidden && (await Retirer(Redacteur, Relance, true)).Code == HttpStatusCode.NotFound, "un lecteur ne retire rien, et un modele repris ne se retire pas");
    Exiger((await Retirer(Redacteur, envoi, true)).Code == HttpStatusCode.OK && (await Liste())[3] is { Retire: true } dernier && dernier.Code == envoi && (await Ouvrir(envoi)).Retire, "un courrier retire passe apres les autres, et s'ouvre encore");
    Exiger((await Retirer(Redacteur, envoi, false)).Code == HttpStatusCode.OK && !(await Ouvrir(envoi)).Retire, "il se remet en service");
    Exiger(await Valeur<int>("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'modele-courrier' AND IdObjet = 'V3_LETTRE_D_ENVOI_PIECES' AND Verbe IN ('a cree', 'a modifie')") == 4, "le journal garde la creation, la version et les deux retraits");
    await app.StopAsync();

    async Task Dossiers() => await Executer(v3.Connexion, """
        INSERT INTO ref.Civilite (Code, Libelle, LibelleDeveloppe, PolitesseSimple) SELECT 'ND', 'ND', N'Madame, Monsieur', N'Salutations.' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = 'ND');
        INSERT INTO v2.INSCRIT_PM VALUES (1, 70, 'SOCIÉTÉ DU BANC', NULL), (2, 71, 'GARAGE DU BANC', NULL);
        SET IDENTITY_INSERT rcs.Personne ON;
        INSERT INTO rcs.Personne (Id, Nature) VALUES (7, 'Morale'), (8, 'Morale');
        SET IDENTITY_INSERT rcs.Personne OFF;
        SET IDENTITY_INSERT rcs.Identite ON;
        INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Civilite, Denomination) VALUES (7, 7, '552100554', NULL, 'SOCIÉTÉ DU BANC'), (8, 8, '552100562', NULL, 'GARAGE DU BANC');
        SET IDENTITY_INSERT rcs.Identite OFF;
        INSERT INTO rcs.TypeRcs (Code) SELECT 'B1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRcs WHERE Code = 'B1');
        INSERT INTO rcs.MotifImmatriculation (Code) SELECT 'C' WHERE NOT EXISTS (SELECT 1 FROM rcs.MotifImmatriculation WHERE Code = 'C');
        SET IDENTITY_INSERT rcs.Dossier ON;
        INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES
            (70, 7, 'B1', '2024B00070', '552100554', '2024-01-10', 'C', '2024-01-10', '1'), (71, 8, 'B1', '2025B00071', '552100562', '2024-01-10', 'C', '2024-01-10', '1');
        SET IDENTITY_INSERT rcs.Dossier OFF;
        """);
}

// ================================================================== 3. LES VRAIS MODELES
await VraisModeles.JouerAsync(Exiger);

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "ModelesCourriersCheck : tous les controles sont verts." : $"ModelesCourriersCheck : {echecs.Count} controle(s) ROUGE(S).");
return echecs.Count == 0 ? 0 : 1;
