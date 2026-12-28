using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
using RigV3.Serveur.Socle.Reglages;

// Banc du LOT 5 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 18/12/2026) :
// TRA-017 (fixer les dates de travail et de fraicheur du greffe), TRA-020 (garder les reglages de traitement propres a chaque greffe),
// TRA-025 (decrire le greffe : son tribunal, ses reglages d'edition et ses demandes en ligne).
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet\socle-transverse.json n'est pas sur ce poste,
// decision du chef du plan) : « a recaler sur le carnet », liste dans docs/reconstruction/transverse-reglages.md. Un controle par
// critere, qui cite son id ; tout refus a son jumeau accepte.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), deux bases jetables (BaseJetable), supprimees en sortie. Toutes les
// migrations du depot y sont jouees. La premiere est la base commune (catalogue, ligne commune des greffes) ET la base V3 du greffe T001 ;
// la seconde, la base V3 du greffe T002. Les tables v2.* sont creees aux types de RIG v2 (RigDatabase\dbo\Tables\*.sql).

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Agent = @"AMITEL\banc.agent";      // BANC Agent : administrateur d'Amitel, role BANC (GESTDATE)
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe : admise, role LIMITE (aucune fonction), pas administrateur
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var aujourdhui = DateTime.Today;
var futur = aujourdhui.AddDays(10);
string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

await using var b1 = await BaseJetable.CreerAsync("TransverseReglagesCheck");
await using var b2 = await BaseJetable.CreerAsync("TransverseReglagesCheckT002");
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
await Migrateur.AppliquerAsync(b1.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(b2.Connexion, Path.Combine(racine, "Base", "migrations"));

async Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<string> Val(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
}

// ============================================================ 0. LES DEUX BASES : comptes, fonction GESTDATE, tables V2

const string Comptes = """
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'EXPL', N'Exploitation');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseReglages'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', @g, s.Id, 0, v.Admin, v.Admin
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT', 1), (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD', 0)) AS v (IdV2, Compte, Nom, Prenom, Abrege, Admin)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE CompteWindows WHEN 'banc.agent' THEN 'BANC' ELSE 'LIMITE' END FROM soc.Compte;
    IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'GESTDATE')
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('GESTDATE', 'Gestion des dates de travail', 'DLL');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'GESTDATE');
    """;
// Les dates de travail : ref.DateTravail, creee par la migration REF-001 (DATE_TRAVAIL de RIG v2 importee, ReglesReferentiels.cs) ; le
// lot 29 du plan-78e3a1ea y a porte la regle (DatesTravail.cs), qui lisait v2.DATE_TRAVAIL quand main n'avait pas encore rejoint origin.
const string ColonnesDates = "(Code, Libelle, DateTravail, AncienneDateTravail, DateFraicheur, EstAutomatique, EstActif, EstAutomatiqueFraicheur)";
await Sql(b1.Connexion, Comptes, ("@g", "T001"));
await Sql(b2.Connexion, Comptes, ("@g", "T002"));
await Sql(b1.Connexion, $"""
    INSERT INTO ref.DateTravail {ColonnesDates} VALUES
        ('WINS', 'Inscriptions', '20260210', NULL, '20260209', 0, 1, 0),
        ('DATW', 'RCS', '20260105', NULL, NULL, 0, 1, 0),
        ('AUTO', 'Automatique', '20250101', NULL, '20240101', 1, 1, 1),
        ('FRAI', 'Fraicheur auto', '20260301', NULL, '20260101', 0, 1, 1),
        ('AUTR', 'Autre date', '20260105', NULL, NULL, 0, 1, 0),
        ('INAC', 'Inactive', '20260105', NULL, NULL, 0, 0, 0);
    """);
// L'ecran « Dates de travail » ecrit la demande GESTDATE du processus, comme RIG v2 (lot 21 du plan-9ec7f16d, 23/12/2026) : il lui faut le
// numero des demandes, au reglage de RIG_DEV. Sans lui le geste est refuse (« Type de numero inconnu : « DMD » »), et le banc sortait rouge.
await Sql(b1.Connexion, """
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
    IF OBJECT_ID(N'v2.DEMANDE') IS NULL
        CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL,
            DMND_NOM varchar(255) NULL, DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL, DMND_EN_COURS bit NULL, DMND_NOM_UTILISATEUR varchar(80) NULL);
    """);
await Sql(b2.Connexion, $"INSERT INTO ref.DateTravail {ColonnesDates} VALUES ('WINS', 'Inscriptions T002', '20260302', NULL, '20260301', 0, 1, 0);");

// Le catalogue (base commune = b1) : T001 sur b1, T002 sur b2. Chaque greffe du catalogue a une vraie base : le planificateur nocturne
// du serveur les ouvre toutes au demarrage (PlanificateurNocturne.PasserAsync).
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql(b1.Connexion, """
    INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) VALUES
        ('T001', N'Greffe du banc', @s, 'RIG_BANC_T001', @v1, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME()),
        ('T002', N'Second greffe du banc', @s, 'RIG_BANC_T002', @v2, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
    -- La ligne commune reprise (RepriseCatalogue) : GRF_PARAM_TEST en Texte, comme une colonne varchar(max).
    INSERT INTO soc.GreffeInfoV2 (CodeGreffe, Colonne, Valeur, Texte, TypeV2, ReprisLe) VALUES
        ('T001', 'GRF_PARAM_TEST', NULL, N'CMDWEB_NEW=1;tribunal_digital=1;WORD_BY_BD= 1;/g 9999;OLD_TAB=1;OLD_TAB=0;ArrivéeNumérisationAllowed=0;CLE_LOCALE=abc', 'varchar(max)', SYSDATETIME()),
        ('T002', 'GRF_PARAM_TEST', NULL, N'PAPERCUT_ACTIF=1;CMDWEB_NEW=0', 'varchar(max)', SYSDATETIME()),
        ('T001', 'GRF_NOM', CONVERT(sql_variant, CONVERT(varchar(80), 'GREFFE BANC')), NULL, 'varchar(80)', SYSDATETIME());
    """, ("@s", instance), ("@v1", b1.Nom), ("@v2", b2.Nom));

var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
authentification.Remove("Data Source");
async Task<WebApplication> Demarrer()
{
    var app = ServeurRig.Construire(["--environment", "Development"], s =>
    {
        s.WebHost.UseTestServer();
        s.Logging.SetMinimumLevel(LogLevel.Warning);
        s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = b1.Connexion;
        s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    });
    await app.StartAsync();
    return app;
}
var app = await Demarrer();
var http = app.GetTestClient();
http.Timeout = TimeSpan.FromSeconds(120);

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Appeler<T>(HttpMethod verbe, string adresse, object? corps, string compte = Agent) where T : class
{
    var req = new HttpRequestMessage(verbe, adresse) { Content = corps is null ? null : JsonContent.Create(corps) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
string Motif(string brut)
{
    try { return JsonDocument.Parse(brut).RootElement.GetProperty("motif").GetString() ?? ""; } catch { return brut; }
}
async Task<DatesTravailGreffe> Dates(string greffe = "T001", string compte = Agent)
{
    var (code, d, brut) = await Appeler<DatesTravailGreffe>(HttpMethod.Get, RoutesReglages.Pour(RoutesReglages.DatesTravail, greffe), null, compte);
    return code == HttpStatusCode.OK && d is not null ? d : throw new InvalidOperationException($"dates {greffe} : {(int)code} {brut}");
}
Task<(HttpStatusCode Code, ResultatDateTravail? R, string Brut)> Modifier(string date, SaisieDateTravail s, string compte = Agent, string greffe = "T001")
    => Appeler<ResultatDateTravail>(HttpMethod.Put, RoutesReglages.Pour(RoutesReglages.DateTravail, greffe, date), s, compte);
async Task<string> Ligne(string code, string connexion)
    => await Val(connexion, """
        SELECT CONCAT_WS('|', CONVERT(varchar(8), DateTravail, 112), ISNULL(CONVERT(varchar(8), DateFraicheur, 112), '-'),
                         CAST(EstAutomatique AS int), CAST(EstAutomatiqueFraicheur AS int), ISNULL(CONVERT(varchar(8), AncienneDateTravail, 112), '-'))
        FROM ref.DateTravail WHERE Code = @c
        """, ("@c", code));
async Task<int> Journal(string connexion, string famille) => int.Parse(await Val(connexion, "SELECT COUNT(*) FROM soc.Journal WHERE Famille = @f", ("@f", famille)), CultureInfo.InvariantCulture);

// ============================================================ TRA-017 : les dates de travail et de fraicheur

Console.WriteLine("--- TRA-017 : fixer les dates de travail et de fraicheur du greffe (GESTDATE)");
var liste = await Dates();
Exiger(string.Join(",", liste.Dates.Select(d => d.Code)) == "AUTO,AUTR,DATW,FRAI,WINS" && liste.PeutModifier
       && liste.Dates.Single(d => d.Code == "WINS") is { Libelle: "Inscriptions", Controlee: true, Automatique: false, FraicheurAutomatique: false, Etat: "À jour" } w
       && w.DateTravail == new DateTime(2026, 2, 10) && w.DateFraicheur == new DateTime(2026, 2, 9) && w.AncienneDateTravail is null
       && liste.Dates.Single(d => d.Code == "AUTR") is { Controlee: false },
    $"TRA-017 CA01 : les dates ACTIVES du greffe, par code (INAC ecartee : DTTRV_ACTIF = 1, DateTravail.cs:48), code, libelle, dates, cases, ancienne date ; " +
    $"WINS et DATW controlees ({string.Join(",", liste.Dates.Select(d => d.Code))})");
var limite = await Dates(compte: Limite);
Exiger(limite.Dates.Length == 5 && !limite.PeutModifier,
    "TRA-017 CA01 (jumeau) : un agent admis sans la fonction GESTDATE lit la meme liste, et la liste dit qu'il ne peut pas la modifier");

var auto = liste.Dates.Single(d => d.Code == "AUTO");
var frai = liste.Dates.Single(d => d.Code == "FRAI");
var wins = liste.Dates.Single(d => d.Code == "WINS");
Exiger(auto.TravailEnVigueur == aujourdhui && auto.FraicheurEnVigueur == aujourdhui
       && frai.TravailEnVigueur == new DateTime(2026, 3, 1) && frai.FraicheurEnVigueur == new DateTime(2026, 3, 1)
       && wins.TravailEnVigueur == new DateTime(2026, 2, 10) && wins.FraicheurEnVigueur == new DateTime(2026, 2, 9)
       && liste.Dates.Single(d => d.Code == "DATW").FraicheurEnVigueur == new DateTime(1800, 1, 1),
    "TRA-017 CA02 : ce qu'un traitement lit (DateTravail.GetDateByCodeDateTravail, DateTravail.cs:63-80) : automatique -> le jour ; fraicheur " +
    "automatique -> la date de travail retenue ; sinon les dates saisies ; une fraicheur vide non automatique -> 01/01/1800, comme RIG v2");
await using (var cn = new SqlConnection(b1.Connexion))
{
    await cn.OpenAsync();
    var absent = await DatesTravail.EnVigueurAsync(cn, null, "ABSENT", aujourdhui, CancellationToken.None);
    var inactive = await DatesTravail.EnVigueurAsync(cn, null, "INAC", aujourdhui, CancellationToken.None);
    var sansCode = await DatesTravail.EnVigueurAsync(cn, null, "", aujourdhui, CancellationToken.None);
    Exiger(absent == (aujourdhui, aujourdhui) && sansCode == (aujourdhui, aujourdhui) && inactive.Travail == new DateTime(2026, 1, 5),
        "TRA-017 CA02 : la porte des traitements (DatesTravail.EnVigueurAsync) : code absent ou vide -> le jour pour les deux ; une date " +
        "INACTIVE se lit quand meme (RIG v2 ne filtre pas DTTRV_ACTIF ici)");
}

var journalAvant = await Journal(b1.Connexion, "reglage");
var futureWins = await Modifier("WINS", new SaisieDateTravail(DateTravail: Jour(futur)));
var futureDatw = await Modifier("DATW", new SaisieDateTravail(DateTravail: futur.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
Exiger(futureWins.Code == HttpStatusCode.UnprocessableEntity && futureWins.R is { Fait: false, Message: DatesTravail.DateFuture }
       && futureDatw.Code == HttpStatusCode.UnprocessableEntity && futureDatw.R?.Message == DatesTravail.DateFuture
       && await Ligne("WINS", b1.Connexion) == "20260210|20260209|0|0|-" && await Ligne("DATW", b1.Connexion) == "20260105|-|0|0|-"
       && await Journal(b1.Connexion, "reglage") == journalAvant,
    $"TRA-017 CA03 : WINS et DATW : une date de travail apres aujourd'hui est refusee, au mot de RIG v2 (« {futureWins.R?.Message} », " +
    $"OPE_DATE_TRAVAIL.cs:85) ; rien n'est ecrit, rien n'est journalise ({(int)futureWins.Code}/{(int)futureDatw.Code} « {futureDatw.R?.Message} » ; " +
    $"WINS {await Ligne("WINS", b1.Connexion)}, DATW {await Ligne("DATW", b1.Connexion)})");
var futureAutre = await Modifier("AUTR", new SaisieDateTravail(DateTravail: Jour(futur)));
var jourWins = await Modifier("WINS", new SaisieDateTravail(DateTravail: Jour(aujourdhui)));
Exiger(futureAutre.Code == HttpStatusCode.OK && futureAutre.R is { Fait: true, Date.Etat: "À jour" } && jourWins.Code == HttpStatusCode.OK
       && await Ligne("WINS", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|20260209|0|0|20260210",
    "TRA-017 CA03 (jumeaux) : la meme date future passe sur un code non controle (AUTR) ; la date du jour passe sur WINS");

var fraicheurFuture = await Modifier("WINS", new SaisieDateTravail(DateFraicheur: Jour(futur)));
Exiger(fraicheurFuture.Code == HttpStatusCode.OK && fraicheurFuture.R is { Fait: true, Avertissement: DatesTravail.FraicheurFuture, Date.Etat: "Fraîcheur à vérifier" }
       && await Ligne("WINS", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|{futur:yyyyMMdd}|0|0|20260210",
    $"TRA-017 CA04 : WINS : une fraicheur apres aujourd'hui AVERTIT (« {fraicheurFuture.R?.Avertissement} ») et s'enregistre (Warning, OPE_DATE_TRAVAIL.cs:91-100)");
var fraicheurPassee = await Modifier("WINS", new SaisieDateTravail(DateFraicheur: Jour(aujourdhui.AddDays(-1))));
Exiger(fraicheurPassee.Code == HttpStatusCode.OK && fraicheurPassee.R is { Fait: true, Avertissement: null, Date.Etat: "À jour" },
    "TRA-017 CA04 (jumeau) : une fraicheur d'hier passe sans avertissement");

Exiger(await Ligne("WINS", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|{aujourdhui.AddDays(-1):yyyyMMdd}|0|0|20260210",
    "TRA-017 CA05 : la fraicheur seule qui change laisse l'ancienne date de travail telle quelle (20260210)");
var autre = await Modifier("AUTR", new SaisieDateTravail(DateTravail: "02/02/2026"));
Exiger(await Ligne("AUTR", b1.Connexion) == $"20260202|-|0|0|{futur:yyyyMMdd}" && autre.R?.Date?.AncienneDateTravail == futur,
    $"TRA-017 CA05 : la date de travail qui change garde la precedente dans DTTRV_ANCIENNE_DATE_TRAVA (DoSauve, OPE_DATE_TRAVAIL.cs:112-114) " +
    $"(AUTR {await Ligne("AUTR", b1.Connexion)})");

var cocheAuto = await Modifier("DATW", new SaisieDateTravail(Automatique: true));
var saisieAuto = await Modifier("DATW", new SaisieDateTravail(DateTravail: "01/01/2026"));
Exiger(cocheAuto.Code == HttpStatusCode.OK && await Ligne("DATW", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|-|1|0|20260105"
       && saisieAuto.Code == HttpStatusCode.UnprocessableEntity && saisieAuto.R?.Message.Contains("automatique", StringComparison.Ordinal) == true,
    $"TRA-017 CA06 : cocher « automatique » met la date du jour (OPE_DATE_TRAVAIL.cs:437) ; la date automatique ne se saisit plus (lecture seule dans RIG v2) " +
    $"(DATW {await Ligne("DATW", b1.Connexion)} ; {(int)saisieAuto.Code} « {saisieAuto.R?.Message} »)");
var cocheFraicheur = await Modifier("AUTR", new SaisieDateTravail(FraicheurAutomatique: true));
var suitTravail = await Modifier("AUTR", new SaisieDateTravail(DateTravail: "03/02/2026"));
Exiger(cocheFraicheur.R is { Fait: true, Avertissement: DatesTravail.FraicheurAutomatiqueRisquee } && await Ligne("AUTR", b1.Connexion) == "20260203|20260203|0|1|20260202"
       && suitTravail.R?.Avertissement is null,
    $"TRA-017 CA06 : cocher la fraicheur automatique avertit (« {cocheFraicheur.R?.Avertissement} », :503) et la fraicheur suit la date de " +
    "travail, a chaque changement (:430)");

var journalApres = await Journal(b1.Connexion, "reglage");
Exiger(jourWins.R?.Message == $"Mise à jour Inscriptions : Date travail 10/02/2026 => {Jour(aujourdhui)};"
       && fraicheurFuture.R?.Message == $"Mise à jour Inscriptions : Date fraicheur 09/02/2026 => {Jour(futur)};"
       && cocheAuto.R?.Message == $"Mise à jour RCS : Date travail 05/01/2026 => {Jour(aujourdhui)}; Date de travail automatique 0 => 1;",
    $"TRA-017 CA07 : le message dit chaque changement « ancien => nouveau » comme le nom de la demande de RIG v2 (DoSauve, :122-137) " +
    $"(« {cocheAuto.R?.Message} »)");
var ecran = await Modifier("WINS", new SaisieDateTravail(DateFraicheur: Jour(aujourdhui.AddDays(-2)), Ecran: "Dates de travail"));
var ligneEcran = await Val(b1.Connexion, """
    SELECT TOP (1) CONCAT_WS('|', Agent, Ecran, Objet, IdObjet, Verbe, Avant, Apres) FROM soc.Journal WHERE Famille = 'reglage' AND IdObjet = 'WINS' ORDER BY Id DESC
    """);
Exiger(journalApres - journalAvant == 8 && ligneEcran.StartsWith("Agent BANC|Dates de travail|la date de travail WINS|WINS|a modifie|", StringComparison.Ordinal)
       && ligneEcran.Contains(aujourdhui.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal),
    $"TRA-017 CA07 : chaque modification faite (8) a SA ligne au journal des gestes de la base du greffe (famille reglage, avant / apres), " +
    $"aucune pour un refus ({journalApres - journalAvant} ; « {ligneEcran[..Math.Min(90, ligneEcran.Length)]}... »)");
var rien = await Modifier("WINS", new SaisieDateTravail(DateFraicheur: Jour(aujourdhui.AddDays(-2))));
var illisible = await Modifier("WINS", new SaisieDateTravail(DateTravail: "31/02/2026"));
var codeFige = await Appeler<ResultatDateTravail>(HttpMethod.Put, RoutesReglages.Pour(RoutesReglages.DateTravail, "T001", "WINS"),
    new { libelle = "Autre libelle" });
Exiger(rien.Code == HttpStatusCode.UnprocessableEntity && rien.R?.Message == "Rien à enregistrer : aucune valeur ne change."
       && illisible.Code == HttpStatusCode.UnprocessableEntity && codeFige.Code == HttpStatusCode.UnprocessableEntity
       && await Journal(b1.Connexion, "reglage") == journalApres + 1,
    "TRA-017 CA07 (jumeaux) : rien a changer, une date illisible, un libelle envoye (il ne se saisit pas : rien ne change) : refus, aucune ligne de plus au journal");

var sansDroit = await Modifier("WINS", new SaisieDateTravail(DateFraicheur: "01/03/2026"), Limite);
var inactiveRefus = await Modifier("INAC", new SaisieDateTravail(DateTravail: "01/03/2026"));
var inconnue = await Modifier("NONE", new SaisieDateTravail(DateTravail: "01/03/2026"));
Exiger(sansDroit.Code == HttpStatusCode.Forbidden && Motif(sansDroit.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'GESTDATE'."
       && await Ligne("WINS", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|{aujourdhui.AddDays(-2):yyyyMMdd}|0|0|20260210"
       && inactiveRefus.Code == HttpStatusCode.NotFound && inconnue.Code == HttpStatusCode.NotFound,
    $"TRA-017 CA08 : sans la fonction GESTDATE, 403 (« {Motif(sansDroit.Brut)} ») et rien d'ecrit ; une date inactive ou inconnue : 404");
var t002 = await Modifier("WINS", new SaisieDateTravail(DateTravail: "05/03/2026"), greffe: "T002");
Exiger(t002.Code == HttpStatusCode.OK && await Ligne("WINS", b2.Connexion) == "20260305|20260301|0|0|20260302"
       && await Ligne("WINS", b1.Connexion) == $"{aujourdhui:yyyyMMdd}|{aujourdhui.AddDays(-2):yyyyMMdd}|0|0|20260210"
       && (await Dates("T002")).Dates.Single().Libelle == "Inscriptions T002" && await Journal(b2.Connexion, "reglage") == 1,
    "TRA-017 CA08 (jumeau) : chaque greffe a ses dates : WINS de T002 change dans la base de T002, celle de T001 ne bouge pas, chacune a son journal");

// L'ECRAN « Dates de travail » (PROC_GESTDATE, remis au lot 5 : Pont/EcransGeneres/Configurer.cs) : la grille envoie ses cellules
// changees a la route des gestes des ecrans generes (Pont/EcranGenere.GesteAsync), que joue EcrivainDatesTravail.cs avec la MEME regle
// (DatesTravail.Decider) ; ses lignes viennent de LecteurDatesTravail.cs. Ses blocs refus / jumeau : tests/EcransGeneresBaseCheck/Jeux/PROC_GESTDATE.gestes.
Task<(HttpStatusCode Code, ResultatGeste? R, string Brut)> Ecran(string code, Dictionary<string, string> valeurs, string compte = Agent)
    => Appeler<ResultatGeste>(HttpMethod.Post, RoutesEcransGeneres.GestesPour("T001", "PROC_GESTDATE"), new GesteEcran(TypeGeste.Modifier, [code], valeurs), compte);
async Task<LigneLue> LigneEcran(string code)
{
    var (c, l, brut) = await Appeler<LignesEcran>(HttpMethod.Get, RoutesEcransGeneres.Pour("T001", "PROC_GESTDATE"), null);
    return c == HttpStatusCode.OK && l?.Lignes.SingleOrDefault(x => x.Id == code) is { } ligne ? ligne : throw new InvalidOperationException($"lignes PROC_GESTDATE : {(int)c} {brut}");
}
// fix-ok: extension du 20/12 (date de TRAVAIL changee a l'ecran, plus la seule fraicheur) ; la 3e retouche avait une cause mesuree : DATW, que CA06
// rend automatique, refusait la date future pour une autre raison (« automatique ne se saisit pas ») -- WINS, controle et non automatique, la remplace.
var travailEcran = aujourdhui.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
var fraicheurEcran = aujourdhui.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
var journalEcran = await Journal(b1.Connexion, "reglage");
var ecranSansDroit = await Ecran("WINS", new() { ["Date de fraîcheur"] = fraicheurEcran }, Limite);
var ecranFutur = await Ecran("WINS", new() { ["Date de travail"] = futur.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
var ecranFait = await Ecran("WINS", new() { ["Date de travail"] = travailEcran, ["Date de fraîcheur"] = fraicheurEcran });
// Lot 20 du plan-78e3a1ea : sans la fonction de l'ecran, c'est la ROUTE des gestes qui refuse (403, { motif } : DroitsDesGestes.cs), avant l'ecrivain.
Exiger(ecranSansDroit.Code == HttpStatusCode.Forbidden && Motif(ecranSansDroit.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'GESTDATE'."
       && ecranFutur.Code == HttpStatusCode.UnprocessableEntity && ecranFutur.R?.Message == DatesTravail.DateFuture
       && ecranFait.Code == HttpStatusCode.OK && ecranFait.R is { Fait: true } fait
       && fait.Message == $"Mise à jour Inscriptions : Date travail {Jour(aujourdhui)} => {Jour(aujourdhui.AddDays(-1))}; Date fraicheur {Jour(aujourdhui.AddDays(-2))} => {Jour(aujourdhui.AddDays(-3))};"
       && await Ligne("WINS", b1.Connexion) == $"{aujourdhui.AddDays(-1):yyyyMMdd}|{aujourdhui.AddDays(-3):yyyyMMdd}|0|0|{aujourdhui:yyyyMMdd}"
       && await Journal(b1.Connexion, "reglage") == journalEcran + 1,
    $"TRA-017 CA10 : l'ecran « Dates de travail » modifie une date par la route de ses gestes, avec la regle de la route PUT : sans GESTDATE, refus " +
    $"({(int)ecranSansDroit.Code} « {Motif(ecranSansDroit.Brut)} ») ; WINS future, refus (« {ecranFutur.R?.Message} ») ; la date de travail et la fraicheur de WINS changees (« {ecranFait.R?.Message} »), " +
    $"une ligne au journal, aucune pour les refus");

// Rechargement : un serveur NEUF sur les memes bases relit la date ecrite, par la route des dates ET par les lignes de l'ecran.
await app.StopAsync();
await app.DisposeAsync();
app = await Demarrer();
http = app.GetTestClient();
var relue = (await Dates()).Dates.Single(d => d.Code == "WINS");
Exiger(relue.DateTravail == aujourdhui.AddDays(-1) && relue.DateFraicheur == aujourdhui.AddDays(-3) && relue.AncienneDateTravail == aujourdhui,
    "TRA-017 CA09 : apres rechargement (serveur arrete puis relance), la date de travail et la fraicheur modifiees se relisent telles qu'ecrites");
var ligneRelue = await LigneEcran("WINS");
Exiger(ligneRelue.Valeurs is [_, _, var travailLu, var fraicheurLue, _, _, var ancienneLue] && travailLu == travailEcran && fraicheurLue == fraicheurEcran
       && ancienneLue == aujourdhui.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && ligneRelue.Groupe == "RCS et endettement" && ligneRelue.Etat == "Validee",
    $"TRA-017 CA10 : apres rechargement, la ligne WINS de l'ecran porte la date de travail et la fraicheur saisies a l'ecran, l'ancienne date gardee " +
    $"({string.Join(" ; ", ligneRelue.Valeurs)})");

// ============================================================ TRA-020 : les reglages de traitement propres a chaque greffe

Console.WriteLine("--- TRA-020 : garder les reglages de traitement propres a chaque greffe (GRF_PARAM_TEST)");
async Task<ReglagesTraitementGreffe> Traitement(string greffe, string compte = Agent)
{
    var (code, r, brut) = await Appeler<ReglagesTraitementGreffe>(HttpMethod.Get, RoutesReglages.Pour(RoutesReglages.Traitement, greffe), null, compte);
    return code == HttpStatusCode.OK && r is not null ? r : throw new InvalidOperationException($"traitement {greffe} : {(int)code} {brut}");
}
Task<(HttpStatusCode Code, ReglagesTraitementGreffe? R, string Brut)> Poser(string greffe, string cle, string? valeur, string compte = Agent)
    => Appeler<ReglagesTraitementGreffe>(HttpMethod.Put, RoutesReglages.Pour(RoutesReglages.ReglageTraitement, greffe, cle),
                                         new SaisieReglageTraitement(valeur, "Réglages de traitement"), compte);
async Task<string> TexteListe(string greffe)
    => await Val(b1.Connexion, "SELECT ISNULL(Texte, '#absent') FROM soc.GreffeInfoV2 WHERE CodeGreffe = @c AND Colonne = 'GRF_PARAM_TEST'", ("@c", greffe));
ReglageTraitement R(ReglagesTraitementGreffe g, string cle) => g.Reglages.Single(r => string.Equals(r.Cle, cle, StringComparison.OrdinalIgnoreCase));

var t1 = await Traitement("T001");
Exiger(R(t1, "CMDWEB_NEW") is { Present: true, Valeur: "1", Actif: true } && R(t1, "tribunal_digital") is { Present: true, Actif: true, SourceV2: not null }
       && R(t1, "WORD_BY_BD") is { Valeur: " 1", Actif: false } && R(t1, "OLD_TAB") is { Valeur: "0", Actif: false }
       && R(t1, "ArrivéeNumérisationAllowed") is { Present: true, Valeur: "0", Actif: false },
    "TRA-020 CA01 : la liste du greffe se lit comme AmiSystem.ListeParametre : cle sans casse ni accent (tribunal_digital, ArrivéeNumérisation...), " +
    "valeur au caractere pres (« 1 » avec un espace n'est pas « 1 »), une cle repetee : la derniere valeur gagne (OLD_TAB=0)");
Exiger(t1.Reglages.Count(r => r.Actif is null) == 1 && R(t1, "CLE_LOCALE") is { Present: true, Valeur: "abc", Actif: null, Regle: null }
       && !t1.Reglages.Any(r => r.Cle.StartsWith('/')) && t1.Liste.Contains("/g 9999", StringComparison.Ordinal),
    "TRA-020 CA01 : une cle qu'aucune fonction de RIG v2 ne lit est montree telle quelle (CLE_LOCALE) ; un morceau sans « = » (« /g 9999 ») n'est pas une cle, il reste dans le texte");
Exiger(t1.Reglages.Length == ReglagesTraitement.Connus.Count + 1
       && R(t1, "FUSION_IMAGES_DEMAT") is { Present: false, Valeur: "", Actif: true } && R(t1, "PAPERCUT_ACTIF") is { Present: false, Actif: false }
       && R(t1, "NewProcDasBen") is { Present: false, Actif: false },
    $"TRA-020 CA02 : les {ReglagesTraitement.Connus.Count} reglages que lit RIG v2 sont tous montres, avec leur regle : absents, FUSION_IMAGES_DEMAT " +
    "est actif (!= \"0\"), PAPERCUT_ACTIF et NewProcDasBen inactifs (== \"1\")");

var t2 = await Traitement("T002");
Exiger(R(t2, "CMDWEB_NEW") is { Valeur: "0", Actif: false } && R(t2, "PAPERCUT_ACTIF") is { Actif: true } && R(t2, "TRIBUNAL_DIGITAL") is { Present: false, Actif: false },
    "TRA-020 CA03 : chaque greffe a SES reglages : T002 n'a ni les nouvelles commandes web ni le tribunal digital de T001, mais PaperCut");
var texteT2 = await TexteListe("T002");
var journalCommun = await Journal(b1.Connexion, "greffe");
var pose = await Poser("T001", "cmdweb_new", "0");
Exiger(pose.Code == HttpStatusCode.OK && await TexteListe("T001") == "CMDWEB_NEW=0;tribunal_digital=1;WORD_BY_BD= 1;/g 9999;OLD_TAB=1;OLD_TAB=0;ArrivéeNumérisationAllowed=0;CLE_LOCALE=abc"
       && await TexteListe("T002") == texteT2 && R((await Traitement("T002")), "CMDWEB_NEW").Valeur == "0",
    "TRA-020 CA03 : modifier CMDWEB_NEW de T001 ne change que SA cle, ecrite comme avant (CMDWEB_NEW), les autres morceaux au caractere pres et " +
    "dans leur ordre ; la liste de T002 ne bouge pas d'un caractere");
var ajout = await Poser("T001", "PAPERCUT_ACTIF", "1");
var retrait = await Poser("T001", "OLD_TAB", null);
Exiger(ajout.Code == HttpStatusCode.OK && retrait.Code == HttpStatusCode.OK
       && await TexteListe("T001") == "CMDWEB_NEW=0;tribunal_digital=1;WORD_BY_BD= 1;/g 9999;ArrivéeNumérisationAllowed=0;CLE_LOCALE=abc;PAPERCUT_ACTIF=1"
       && retrait.R is { } vue && R(vue, "PAPERCUT_ACTIF").Actif == true && R(vue, "OLD_TAB") is { Present: false },
    "TRA-020 CA03 : une cle absente s'ajoute a la fin ; une valeur nulle retire la cle, toutes ses occurrences (ListeParametre.DelParametre)");
var ligneGreffe = await Val(b1.Connexion, """
    SELECT TOP (1) CONCAT_WS('|', Agent, Ecran, Objet, IdObjet, Verbe, Avant, Apres) FROM soc.Journal WHERE Famille = 'greffe' ORDER BY Id DESC
    """);
Exiger(await Journal(b1.Connexion, "greffe") == journalCommun + 3
       && ligneGreffe.StartsWith("Agent BANC|Réglages de traitement|le reglage de traitement OLD_TAB du greffe T001|T001|a supprime|", StringComparison.Ordinal)
       && await Journal(b2.Connexion, "greffe") == 0,
    $"TRA-020 CA04 : chaque modification va au journal de la base COMMUNE (famille greffe), dans sa transaction, avant / apres (« {ligneGreffe} »)");

var avantRefus = await TexteListe("T001");
var refusDroit = await Poser("T001", "CMDWEB_NEW", "1", Limite);
var refusPointVirgule = await Poser("T001", "CMDWEB_NEW", "1;TRIBUNAL_DIGITAL=0");
var refusCle = await Poser("T001", "A=B", "1");
var dejaLa = await Poser("T001", "CMDWEB_NEW", "0");
Exiger(refusDroit.Code == HttpStatusCode.Forbidden && refusPointVirgule.Code == HttpStatusCode.BadRequest && refusCle.Code == HttpStatusCode.BadRequest
       && dejaLa.Code == HttpStatusCode.Conflict && await TexteListe("T001") == avantRefus && await Journal(b1.Connexion, "greffe") == journalCommun + 3
       && !(await Traitement("T001", Limite)).PeutModifier && (await Traitement("T001")).PeutModifier,
    "TRA-020 CA04 : un agent qui n'a pas le droit de modifier le greffe (OPE_EDITER_GREFFE.cs:30-38) : 403 ; une valeur avec « ; » (elle couperait " +
    "la liste), une cle avec « = » : 400 ; la meme valeur : 409 ; rien d'ecrit ni de journalise ; il lit quand meme, et la vue le dit");
var egal = await Poser("T001", "CLE_LOCALE", "x=y");
Exiger(egal.Code == HttpStatusCode.OK && egal.R is { } ve && R(ve, "CLE_LOCALE").Valeur == "x=y",
    "TRA-020 CA04 (jumeau) : une valeur avec « = » passe : la cle se coupe au PREMIER « = » (SetParametreUnique)");

await using (var commune = new SqlConnection(b1.Connexion))
{
    await commune.OpenAsync();
    var l1 = await ReglagesTraitement.LireAsync(commune, "T001");
    var l2 = await ReglagesTraitement.LireAsync(commune, "T002");
    Exiger(l1.Actif(ReglagesTraitement.TribunalDigital) && !l2.Actif(ReglagesTraitement.TribunalDigital) && l2.Actif(ReglagesTraitement.PaperCut)
           && !l1.Actif(ReglagesTraitement.NumerisationArrivee) && l2.Actif(ReglagesTraitement.NumerisationArrivee),
        "TRA-020 CA05 : la porte des fonctions de la V3 (ReglagesTraitement.LireAsync puis Actif) rend, greffe par greffe, ce que RIG v2 en tire");
    // Un greffe sans liste (la reprise n'a pas pose sa ligne GRF_PARAM_TEST) : T002, sa ligne retiree.
    await Sql(b1.Connexion, "DELETE FROM soc.GreffeInfoV2 WHERE CodeGreffe = 'T002' AND Colonne = 'GRF_PARAM_TEST';");
    var sans = await ReglagesTraitement.LireAsync(commune, "T002");
    Exiger(!sans.Cles.Any() && !sans.Actif(ReglagesTraitement.PaperCut) && sans.Actif(ReglagesTraitement.FusionImagesDemat)
           && sans.Actif(ReglagesTraitement.NumerisationArrivee) && (await Traitement("T002")).Reglages.All(r => !r.Present),
        "TRA-020 CA05 : un greffe sans liste a chaque reglage a sa valeur par defaut de RIG v2 (PaperCut inactif ; fusion des images et numerisation a l'arrivee actives)");
}
var cree = await Poser("T002", "XSIGN_APP", "1");
var inconnu = await Appeler<ReglagesTraitementGreffe>(HttpMethod.Get, RoutesReglages.Pour(RoutesReglages.Traitement, "T999"), null);
Exiger(cree.Code == HttpStatusCode.OK && await TexteListe("T002") == "XSIGN_APP=1" && inconnu.Code == HttpStatusCode.NotFound,
    $"TRA-020 CA05 : la premiere modification d'un greffe sans liste la cree (« {await TexteListe("T002")} ») ; un greffe hors du catalogue : 404");

// ============================================================ TRA-025 : decrire le greffe

Console.WriteLine("--- TRA-025 : decrire le greffe (tribunal, reglages d'edition, demandes en ligne)");
await Sql(b1.Connexion, """
    CREATE TABLE v2.INFO_GREFFE (CODE_GREFFE varchar(4) NOT NULL PRIMARY KEY, BASE_GREFFE varchar(80) NULL, USER_SQL varchar(32) NULL,
        PWD_SQL varchar(16) NULL, PWD_GREFFE varchar(8) NULL, LIGNE_ADRESSE varchar(70) NULL, CODE_POSTAL varchar(10) NULL, VILLE varchar(70) NULL,
        SIREN varchar(9) NULL, NOM_TGI varchar(40) NULL, NOM_COUR_APPEL varchar(40) NULL, ADRESSE_MAIL_RCS varchar(70) NULL, GESTION_ARCHIVE bit NOT NULL,
        DEBUT_ANNEE_GREFFE datetime NULL);
    INSERT INTO v2.INFO_GREFFE VALUES ('T001', 'RIG_BANC_T001', 'rig_banc', 'SecretSql42', 'Pwd9', '1 place du Palais', '69000', 'Villebanc',
        '123456789', 'Tribunal judiciaire de Villebanc', 'Cour d''appel de Villebanc', 'rcs@banc.example', 1, '20260101');
    CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_LIBELLE_ECRAN varchar(50) NOT NULL,
        R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NOT NULL, R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NOT NULL,
        R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NOT NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NOT NULL);
    INSERT INTO v2.TYPE_GREFFE VALUES ('TC', 'Tribunal de commerce', 'greffe du tribunal de commerce', 'GREFFE DU TRIBUNAL DE COMMERCE',
        'tribunal de commerce', 'TRIBUNAL DE COMMERCE');
    CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NOT NULL,
        R_CODEGREFFE_NOM_GREFFE varchar(128) NOT NULL, R_CODEGREFFE_NOM_TRIBUNAL varchar(128) NULL, R_CODEGREFFE_VILLE varchar(35) NOT NULL,
        R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL, R_CODEGREFFE_PHONE_STANDARD varchar(10) NULL, R_CODEGREFFE_EMAIL varchar(35) NULL,
        R_CODEGREFFE_SITE_INTERNET varchar(max) NULL, R_CODEGREFFE_CODE_POSTAL varchar(9) NULL, R_CODEGREFFE_LOCALITE_POSTALE varchar(35) NULL);
    INSERT INTO v2.CODE_GREFFE VALUES ('T001', 'TC', 'GREFFE DU TRIBUNAL DE COMMERCE DE VILLEBANC', 'TRIBUNAL DE COMMERCE DE VILLEBANC', 'VILLEBANC',
        'GTC de Villebanc', '0400000000', 'greffe@banc.example', 'https://banc.example', '69000', 'VILLEBANC'),
        ('T009', 'TC', 'AUTRE GREFFE', NULL, 'AILLEURS', NULL, NULL, NULL, NULL, NULL, NULL);
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(128) NULL, PRMED_NOM_MAJ varchar(128) NULL, PRMED_DE_NOM_MIN varchar(128) NULL,
        PRMED_DE_NOM_MAJ varchar(128) NULL, PRMED_VILLE_MIN varchar(35) NULL, PRMED_VILLE_MAJ varchar(35) NULL, PRMED_DE_VILLE_MIN varchar(35) NULL,
        PRMED_DE_VILLE_MAJ varchar(35) NULL, PRMED_ABREGE_MIN varchar(35) NULL, PRMED_ABREGE_MAJ varchar(35) NULL, PRMED_ADRESSE_MIN varchar(max) NULL,
        PRMED_ADRESSE_MAJ varchar(max) NULL, PRMED_ADRESSE_ENTETE1 varchar(max) NULL, PRMED_ADRESSE_ENTETE2 varchar(max) NULL,
        PRMED_TELEPHONE varchar(30) NULL, PRMED_TELECOPIE varchar(30) NULL, PRMED_ADRESSE_TRIBUNAL varchar(max) NULL);
    INSERT INTO v2.PARAM_EDITIONS VALUES ('Villebanc', 'VILLEBANC', 'de Villebanc', 'DE VILLEBANC', 'Villebanc', 'VILLEBANC', 'de Villebanc',
        'DE VILLEBANC', 'TC Villebanc', 'TC VILLEBANC', '1 place du Palais', '1 PLACE DU PALAIS', 'Palais de Justice', '69000 Villebanc',
        '04.00.00.00.00', NULL, '1 place du Palais|69000 Villebanc');
    CREATE TABLE v2.WEB_PARAMETRAGE (WBPRM_CODE varchar(10) NOT NULL, WBPRM_LIBELLE varchar(100) NOT NULL, WBPRM_TYPE varchar(50) NOT NULL);
    INSERT INTO v2.WEB_PARAMETRAGE VALUES ('REQ', N'Requêtes', 'TYPE_WEB'), ('ASS', N'Assignations', 'TYPE_WEB'), ('XX', N'Autre liste', 'AUTRE_TYPE');
    CREATE TABLE v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_NATUREAFFA_TYPE_WEB varchar(10) NULL);
    INSERT INTO v2.NATURE_AFFAIRE VALUES ('NA02', 'REQ'), ('NA01', 'REQ'), ('NA03', 'ASS'), ('NA04', NULL);
    """);
// Le tribunal se lit au modele cible REF-002 (lot 34) : ref.InformationGreffe, ref.Greffe et ref.TypeGreffe, que l'import a sens unique remplit
// depuis la V2 -- les lignes V2 ci-dessus y passent par le vrai moteur et ses regles (tests/Communs/ImportReferentiels.cs, decision du lot 30).
// Puis la V2 dit AUTRE CHOSE : v2.INFO_GREFFE, v2.CODE_GREFFE et v2.TYPE_GREFFE restent dans la base, « perimes », en piege.
await ImportReferentiels.ImporterAsync(b1.Connexion, "TYPE_GREFFE", "CODE_GREFFE", "INFO_GREFFE");
await Sql(b1.Connexion, """
    UPDATE v2.TYPE_GREFFE SET R_TYPEGREFFE_LIBELLE_ECRAN = 'Type perime de la V2', R_TYPEGREFFE_NOM_GREFFE_MIN = 'greffe perime de la v2',
        R_TYPEGREFFE_NOM_GREFFE_MAJ = 'GREFFE PERIME DE LA V2', R_TYPEGREFFE_NOM_TRIBUNAL_MIN = 'tribunal perime de la v2',
        R_TYPEGREFFE_NOM_TRIBUNAL_MAJ = 'TRIBUNAL PERIME DE LA V2';
    UPDATE v2.CODE_GREFFE SET R_CODEGREFFE_NOM_GREFFE = 'GREFFE PERIME DE LA V2', R_CODEGREFFE_VILLE = 'PERIMEE', R_CODEGREFFE_DEVELOPPE_EDIT = 'GTC perime'
    WHERE R_CODEGREFFE_VALEUR = 'T001';
    UPDATE v2.INFO_GREFFE SET NOM_TGI = 'Tribunal judiciaire perime', LIGNE_ADRESSE = 'adresse perimee de la V2';
    """);
async Task<(HttpStatusCode Code, DescriptionGreffe? D, string Brut)> Decrire(string greffe, string compte = Agent)
    => await Appeler<DescriptionGreffe>(HttpMethod.Get, RoutesReglages.Pour(RoutesReglages.Description, greffe), null, compte);
var (codeDesc, desc, brutDesc) = await Decrire("T001");
string V(DescriptionGreffe d, string colonne) => d.Tribunal.Valeurs.Concat(d.Editions.Valeurs).FirstOrDefault(v => v.Colonne == colonne)?.Valeur ?? "#absente";
Exiger(codeDesc == HttpStatusCode.OK && desc is { Tribunal: { Code: "T001", Nom: "GREFFE DU TRIBUNAL DE COMMERCE DE VILLEBANC", TypeGreffe: "Tribunal de commerce",
           NomGreffe: "greffe du tribunal de commerce", NomTribunal: "tribunal de commerce", Ville: "VILLEBANC" } }
       && V(desc, "NomTgi") == "Tribunal judiciaire de Villebanc" && V(desc, "LigneAdresse") == "1 place du Palais" && V(desc, "CourrielRcs") == "rcs@banc.example"
       && V(desc, "NomTribunal") == "TRIBUNAL DE COMMERCE DE VILLEBANC" && V(desc, "LibelleDeveloppe") == "GTC de Villebanc"
       && V(desc, "NomTribunalMajuscule") == "TRIBUNAL DE COMMERCE",
    "TRA-025 CA01 : le tribunal du greffe : sa ligne ref.Greffe et son ref.TypeGreffe (nom, type, « greffe du tribunal de commerce »), et " +
    "ref.InformationGreffe (tribunal judiciaire, adresse, courriels...), lus dans SA base");
// Lot 34 : une seule source pour l'identite du greffe. La V2 dit « perime » (X), ref le vrai (Y) : la description montre Y, sous les noms de ref.
// Rebrancher la lecture sur v2 (GreffeEditions.TribunalAsync, ou SELECT * FROM v2.INFO_GREFFE) rend ce controle rouge.
var tablesTribunal = desc!.Tribunal.Valeurs.Select(v => v.Table).Distinct().Order().ToArray();
var tablesType = desc.Editions.Valeurs.Where(v => v.Colonne is "TypeGreffeMin" or "TypeTribunalMin" or "TypeGTC").Select(v => v.Table).Distinct().Order().ToArray();
Exiger(!brutDesc.Contains("perime", StringComparison.OrdinalIgnoreCase)
       && tablesTribunal.SequenceEqual(["ref.Greffe", "ref.InformationGreffe", "ref.TypeGreffe"]) && tablesType.SequenceEqual(["ref.Greffe", "ref.TypeGreffe"]),
    $"TRA-025 CA01 : v2.TYPE_GREFFE, v2.CODE_GREFFE et v2.INFO_GREFFE disent « perime », ref.TypeGreffe, ref.Greffe et ref.InformationGreffe le vrai : la " +
    $"description montre ref, et ses libelles le nomment (tables {string.Join(", ", tablesTribunal)} ; type du greffe : {string.Join(", ", tablesType)})");
Exiger(!brutDesc.Contains("SecretSql42", StringComparison.Ordinal) && !brutDesc.Contains("Pwd9", StringComparison.Ordinal)
       && !brutDesc.Contains("rig_banc", StringComparison.Ordinal) && !brutDesc.Contains("PWD_", StringComparison.Ordinal) && V(desc, "CodePostal") == "69000",
    "TRA-025 CA01 : ni le compte SQL ni les mots de passe d'INFO_GREFFE (USER_SQL, PWD_SQL, PWD_GREFFE) ne sortent ; les autres colonnes, oui");
Exiger(desc!.Editions is { Lignes: 1, Anomalie: null } e1
       && string.Join(",", e1.Valeurs.Take(17).Select(v => v.Colonne)) == string.Join(",", DescriptionDuGreffe.ColonnesEdition.Select(c => c.Colonne))
       && V(desc, "PRMED_VILLE_MAJ") == "VILLEBANC" && V(desc, "PRMED_TELECOPIE") == "" && V(desc, "PRMED_ADRESSE_TRIBUNAL") == "1 place du Palais|69000 Villebanc"
       && V(desc, "TypeEtNomGreffeMin") == "greffe du tribunal de commerce de Villebanc" && V(desc, "TypeEtNomTribunalMaj") == "TRIBUNAL DE COMMERCE DE VILLEBANC"
       && V(desc, "TypeGTC") == "GTC de Villebanc",
    "TRA-025 CA02 : les reglages d'edition : les 17 colonnes de PARAM_EDITIONS dans l'ordre de RigGreffe.ParamEdition, et ce qu'une maquette en lit " +
    "(« greffe du tribunal de commerce de Villebanc », TypeGTC), composes comme RigGreffe.cs:1702-1711");
await Sql(b1.Connexion, """
    UPDATE v2.PARAM_EDITIONS SET PRMED_VILLE_MAJ = 'VILLEBANC-SUR-MER';
    INSERT INTO v2.PARAM_EDITIONS (PRMED_VILLE_MAJ) VALUES ('SECONDE LIGNE');
    """);
var deux = (await Decrire("T001")).D!;
string premiere;
await using (var cn = new SqlConnection(b1.Connexion))
{
    await cn.OpenAsync();
    await using var cmd = new SqlCommand("SELECT TOP (1) * FROM v2.PARAM_EDITIONS", cn);   // la lecture du moteur des documents (lot 1)
    await using var r = await cmd.ExecuteReaderAsync();
    await r.ReadAsync();
    premiere = r.GetString(r.GetOrdinal("PRMED_VILLE_MAJ"));
}
Exiger(V(deux, "PRMED_VILLE_MAJ") == premiere && premiere == "VILLEBANC-SUR-MER" && deux.Editions is { Lignes: 2, Anomalie: { } an }
       && an.Contains("la première sert aux documents", StringComparison.Ordinal) && deux.Manques.Contains(an),
    $"TRA-025 CA03 : la description montre la ligne que le moteur des documents lit (TOP (1), « {premiere} »), relue a chaque appel ; deux lignes : " +
    $"l'anomalie est dite (« {deux.Editions.Anomalie} »)");
await Sql(b1.Connexion, "DELETE FROM v2.PARAM_EDITIONS;");
var vide = (await Decrire("T001")).D!;
Exiger(vide.Editions is { Lignes: 0, Valeurs.Length: 0, Anomalie: { } av } && av.StartsWith("PARAM_EDITIONS est vide", StringComparison.Ordinal),
    $"TRA-025 CA03 (jumeau) : sans ligne, la description le dit (« {vide.Editions.Anomalie} ») au lieu de montrer des valeurs vides");
Exiger(desc.DemandesEnLigne.Length == 2 && desc.DemandesEnLigne[0] is { Code: "ASS", Libelle: "Assignations", NaturesAffaire: ["NA03"] }
       && desc.DemandesEnLigne[1] is { Code: "REQ", NaturesAffaire: ["NA01", "NA02"] } && desc.DemandesEnLigne.All(r => r.Code != "XX"),
    "TRA-025 CA04 : les demandes en ligne : les rubriques TYPE_WEB de WEB_PARAMETRAGE par code (SousOPE_INTERNET.cs:23-26) et les natures d'affaire " +
    "qui s'y rangent ; une autre liste de WEB_PARAMETRAGE (AUTRE_TYPE) n'y est pas");
var (code2, desc2, _) = await Decrire("T002");
var inconnuDesc = await Decrire("T999");
var limiteDesc = await Decrire("T001", Limite);
Exiger(code2 == HttpStatusCode.OK && desc2 is { Tribunal.Nom: "Second greffe du banc", DemandesEnLigne.Length: 0 }
       && desc2.Manques.Count(m => m.Contains("n'est pas dans la base du greffe", StringComparison.Ordinal)) == 2
       && desc2.Manques.Count(m => m.Contains("ref.InformationGreffe", StringComparison.Ordinal) || m.Contains("ref.Greffe", StringComparison.Ordinal)) == 2
       && inconnuDesc.Code == HttpStatusCode.NotFound && limiteDesc.Code == HttpStatusCode.OK,
    $"TRA-025 CA05 : un greffe dont la base n'a pas ces tables (T002) : son nom du catalogue, et ce qui manque, nomme ({string.Join(" / ", desc2?.Manques ?? [])}) ; " +
    "greffe inconnu : 404 ; tout agent admis lit la description (RIG v2 n'a pas d'ecran qui l'ecrive)");

// ============================================================ Le groupe : chaque route exige un agent admis

var sansSession = await new HttpClient(app.GetTestServer().CreateHandler()) { BaseAddress = http.BaseAddress }
    .GetAsync(RoutesReglages.Pour(RoutesReglages.DatesTravail, "T001"));
Exiger(sansSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
    $"acces : sans session, la route des dates de travail est refusee ({(int)sansSession.StatusCode}) ; la politique AgentAdmis est sur le groupe");

await app.StopAsync();
await app.DisposeAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseReglagesCheck : VERT" : $"TransverseReglagesCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;
