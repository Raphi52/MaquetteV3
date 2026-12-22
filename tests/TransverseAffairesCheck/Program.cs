using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Affaires;
using RigV3.Serveur.Socle.Greffes;

// Banc du LOT 7 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 18/12/2026) :
// TRA-006 (rechercher une affaire et y rattacher une demande), TRA-007 (liberer une affaire restee verrouillee par un agent), TRA-008
// (chercher un dossier, une affaire ou une instance depuis n'importe quel ecran).
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet\socle-transverse.json n'est pas sur ce poste,
// decision du chef du plan) : « a recaler sur le carnet », liste dans docs/reconstruction/transverse-affaires.md. Un controle par
// critere, qui cite son id ; tout refus a son jumeau accepte.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie. Toutes les
// migrations du depot y sont jouees ; c'est a la fois la base commune (catalogue, comptes) et la base V3 du greffe T001 du catalogue.
// Les tables v2.* lues et ecrites sont creees aux types de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu en lecture seule le 18/12/2026).

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T001";
const string Agent = @"AMITEL\banc.agent";      // BANC Agent, IdV2 101, role BANC : RECHAFF, LIBAFFAIRE, EXPCOMPTA
const string SansInpi = @"AMITEL\banc.compta";  // DURAND Lea, IdV2 105, role SANSINPI : RECHAFF, LIBAFFAIRE (pas EXPCOMPTA)
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe, IdV2 104, role LIMITE : aucune fonction
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var aa = DateTime.Today.ToString("yy", CultureInfo.InvariantCulture);

await using var b = await BaseJetable.CreerAsync("TransverseAffairesCheck");
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));

async Task Sql(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
async Task<string> Val(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
}

// ============================================================ 0. LA BASE : comptes, fonctions, tables V2, affaires

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'EXPL', N'Exploitation');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseAffaires'), ('SANSINPI', 'Banc : sans EXPCOMPTA'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, 0
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT'), (102, 'banc.second', 'MARTIN', 'Paul', 'PMAR'),
                 (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD'), (105, 'banc.compta', 'DURAND', 'Lea', 'LDUR'))
         AS v (IdV2, Compte, Nom, Prenom, Abrege)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role)
    SELECT Id, CASE CompteWindows WHEN 'banc.agent' THEN 'BANC' WHEN 'banc.second' THEN 'BANC' WHEN 'banc.compta' THEN 'SANSINPI' ELSE 'LIMITE' END FROM soc.Compte;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
    SELECT v.Code, v.Libelle, v.TypeV2
    FROM (VALUES ('RECHAFF', 'Recherche Affaire', 'DLL'), ('LIBAFFAIRE', 'Liberation d''affaire', 'DLL'), ('EXPCOMPTA', 'EXPCOMPTA', 'FONCVB6'))
         AS v (Code, Libelle, TypeV2)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'RECHAFF'), ('BANC', 'LIBAFFAIRE'), ('BANC', 'EXPCOMPTA'),
                                                         ('SANSINPI', 'RECHAFF'), ('SANSINPI', 'LIBAFFAIRE');

    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMND_ID_AFFRE int NULL, DMND_NUM_DEMANDE varchar(11) NOT NULL,
        DMND_NOM varchar(255) NULL, DMND_NUM_INDICATIF varchar(14) NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL DEFAULT (0),
        DMND_CODE_PROSS varchar(40) NULL, DMND_DATE_CREATION datetime NULL DEFAULT (getdate()), DMND_DATE_MODIFICATION datetime NULL);
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(1, 1) NOT NULL PRIMARY KEY, AFFRE_ID_UTLST_CREATION int NULL, AFFRE_ID_UTLST_EN_COURS int NULL,
        AFFRE_DATE_CREATION datetime NULL, AFFRE_LIBELLE varchar(70) NULL, AFFRE_INPI_MONTANT_TTC money NULL);
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NULL, FACTU_ID_CLIEN int NULL,
        FACTU_MONTANT_TTC money NULL);
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_NUMERO_TITRE varchar(32) NULL, ENCMT_DESIGNATION_PAYEUR varchar(100) NULL);
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_ENCMT int NULL, VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL,
        VENTI_MONTANT money NULL);
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_NUM_DEMANDE varchar(11) NULL,
        ARTUT_NUMERO_FACTURE varchar(25) NULL, ARTUT_MONTANT_TTC money NULL, ARTUT_ID_CLIEN int NULL);
    CREATE TABLE v2.EXPRIMER (X_EXPRM_ID_DMND int NOT NULL, X_EXPRM_ID_CLIEN int NULL);
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, INSTN_ID_AFFRE int NULL, INSTN_NOM_COURANT varchar(255) NULL,
        INSTN_DATE_ENROLEMENT datetime NULL, INSTN_NUM_ROLE varchar(14) NULL, INSTN_NUM_REP_GENERAL varchar(14) NULL);
    CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PRCLL_NUM_PC varchar(14) NULL,
        PRCLL_NOM_AFFAIRE varchar(255) NULL, PRCLL_DATE_OUVERTURE datetime NULL);
    """);

// Les affaires 1 a 12 (4 et 7 tenues par MARTIN Paul, 8 par l'agent lui-meme, 9 par un compte inconnu, 5 liee a l'INPI), puis 12 « SERIE » de 2025.
await Sql("""
    INSERT INTO v2.AFFAIRE (AFFRE_LIBELLE, AFFRE_DATE_CREATION, AFFRE_ID_UTLST_EN_COURS, AFFRE_INPI_MONTANT_TTC) VALUES
        ('Affaire ALPHA', '20260110 09:00', NULL, NULL), ('Affaire BETA', '20260215 09:00', NULL, NULL), ('Affaire GAMMA', '20260320 08:00', NULL, NULL),
        ('Affaire DELTA', '20260325 17:30', 102, NULL), ('Affaire EPSILON INPI', '20260401 09:00', NULL, 12.50), ('Affaire ZETA', '20260402 09:00', NULL, NULL),
        ('Affaire ETA', '20260403 09:00', 102, NULL), ('Affaire THETA', '20260404 09:00', 101, NULL), ('Affaire IOTA', '20260405 09:00', 999, NULL),
        ('Affaire KAPPA', '20260406 09:00', NULL, NULL), ('Affaire LAMBDA', '20260407 09:00', NULL, NULL), ('Affaire MU', '20260408 09:00', NULL, NULL);
    INSERT INTO v2.AFFAIRE (AFFRE_LIBELLE, AFFRE_DATE_CREATION)
    SELECT TOP (12) CONCAT('Affaire SERIE ', ROW_NUMBER() OVER (ORDER BY (SELECT 1))), '20250610' FROM sys.all_objects;
    """);
async Task Demande(string numero, string nom, int affaire, string? dossier = null)
    => await Sql("INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE, DMND_NUM_INDICATIF) " +
                 "VALUES (@n, @nom, 'Q', 'IMMAT', @a, @d)", ("@n", numero), ("@nom", nom), ("@a", affaire), ("@d", dossier));
await Demande("D2600000001", "Immatriculation - ALPHA SARL", 1);
await Demande("D2600000002", "Depot - BETA CONSEIL", 2);
await Demande("D2600000003", "Modification - GAMMA", 3);
await Demande("D2600000004", "Depot des comptes - GAMMA", 3);
await Demande("D2600000005", "Modification - DELTA", 4);
await Demande("D2600000006", "Formalite INPI - EPSILON", 5);
await Demande("D2600000007", "Avoir de la facture N° 26-000001", 6);
await Demande("D2600000008", "Inscription - ZETA", 6);
await Demande("D2600000009", "Radiation - ETA", 7);
await Demande("D2600000010", "Assignation - KAPPA", 10, "2019B00001");
await Demande("D2600000011", "Modification - LAMBDA", 11, "2020B00011");
// Les clients (rec.Client) : ALPHA SARL facturee sur D01, BETA CONSEIL intervenante de D03, GAMMA AUDIT cliente d'un article de l'affaire 11.
await Sql("""
    INSERT INTO rec.Client (Abrege, NumeroCompte, Nom, Type, EstComptePc, EstCompteWeb) VALUES
        ('ALPH', '411ALPH', 'ALPHA SARL', 'D', 0, 0), ('BETC', '411BETC', 'BETA CONSEIL', 'D', 0, 0), ('GAMA', '411GAMA', 'GAMMA AUDIT', 'D', 0, 0);
    """);
var idAlpha = await Val("SELECT Id FROM rec.Client WHERE Abrege = 'ALPH'");
var idBeta = await Val("SELECT Id FROM rec.Client WHERE Abrege = 'BETC'");
var idGamma = await Val("SELECT Id FROM rec.Client WHERE Abrege = 'GAMA'");
await Sql($"""
    INSERT INTO v2.FACTURE VALUES ('{aa}-000123', 'D2600000001', {idAlpha}, 30), ('25-000045', 'D2600000004', NULL, 12);
    INSERT INTO v2.EXPRIMER VALUES ((SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000003'), {idBeta});
    -- Affaire 1 : deux encaissements (CHQ001 de Cabinet Dupont, CHQ003 de Banque Beta) ; affaire 2 : CHQ002 ; affaire 6 : CHQ006.
    INSERT INTO v2.ENCAISSEMENT VALUES (1, 'CHQ001', 'Cabinet Dupont'), (2, 'CHQ002', 'Banque Beta'), (3, 'CHQ003', 'Banque Beta'), (6, 'CHQ006', 'Zeta');
    INSERT INTO v2.VENTILATION VALUES (1, 1, 1, NULL, 100), (3, 3, 1, NULL, 20), (2, 2, 2, NULL, 50), (6, 6, 6, NULL, 40);
    INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_AFFRE, ARTUT_NUM_DEMANDE, ARTUT_NUMERO_FACTURE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN) VALUES
        (1, 'D2600000001', '{aa}-000123', 30, {idAlpha}), (2, 'D2600000002', NULL, 25, NULL), (6, 'D2600000008', NULL, 10, NULL),
        (11, 'D2600000011', NULL, 5, {idGamma});
    INSERT INTO v2.INSTANCE (INSTN_ID_AFFRE, INSTN_NOM_COURANT, INSTN_DATE_ENROLEMENT, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL)
    VALUES (10, 'La SA MATEC HOLDING # LA SA 3C', '20260406', '2026CI00022', '2026004395');
    INSERT INTO v2.INSTANCE (INSTN_NOM_COURANT, INSTN_NUM_ROLE)
    SELECT TOP (12) CONCAT('SERIE instance ', ROW_NUMBER() OVER (ORDER BY (SELECT 1))), CONCAT('2026CI9', RIGHT(CONCAT('000', ROW_NUMBER() OVER (ORDER BY (SELECT 1))), 4))
    FROM sys.all_objects;
    INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE) VALUES ('2023RJ0021', 'TRANSNORD SA', '20230502');
    """);

// Le greffe T001 au catalogue : sa base V3 est cette base jetable, sur le SQL Server des bancs.
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql("INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
          "VALUES (@c, N'Greffe du banc', @s, 'RIG_BANC_T001', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
          ("@c", Greffe), ("@s", instance), ("@v3", b.Nom));
var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
authentification.Remove("Data Source");

await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = b.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
});
await app.StartAsync();
var http = app.GetTestClient();
http.Timeout = TimeSpan.FromSeconds(120);

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Poster<T>(string route, object? corps, string compte = Agent) where T : class
{
    var req = new HttpRequestMessage(HttpMethod.Post, RoutesSocleAffaires.Pour(route, Greffe)) { Content = JsonContent.Create(corps ?? new { }) };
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
async Task<(HttpStatusCode Code, AffairesTrouvees? R, string Brut)> Rechercher(CriteresAffaire q, string compte = Agent)
    => await Poster<AffairesTrouvees>(RoutesSocleAffaires.Rechercher, q, compte);
async Task<string> Ids(CriteresAffaire q)
{
    var (code, r, brut) = await Rechercher(q);
    return code == HttpStatusCode.OK && r is not null ? string.Join(",", r.Affaires.Select(a => a.Id)) : $"{(int)code} {brut}";
}
async Task<(HttpStatusCode Code, ResultatGeste? R, string Brut)> Rattacher(string demande, int affaire, string compte = Agent)
    => await Poster<ResultatGeste>(RoutesSocleAffaires.Rattacher, new RattachementDemande(demande, affaire), compte);
async Task<(HttpStatusCode Code, ResultatGeste? R, string Brut)> Liberer(string[] ids, string compte = Agent)
    => await Poster<ResultatGeste>(RoutesSocleAffaires.Liberer, new LiberationAffaires(ids), compte);
async Task<AffairesVerrouillees> Verrouillees(string compte = Agent)
{
    var (code, v, brut) = await Poster<AffairesVerrouillees>(RoutesSocleAffaires.Verrouillees, null, compte);
    return code == HttpStatusCode.OK && v is not null ? v : throw new InvalidOperationException($"verrouillees : {(int)code} {brut}");
}
async Task<DossierTrouve[]> Trouver(string texte)
{
    var (code, d, brut) = await Poster<DossiersTrouves>(RoutesSocleAffaires.Trouver, new TexteCherche(texte));
    return code == HttpStatusCode.OK && d is not null ? d.Elements : throw new InvalidOperationException($"trouver « {texte} » : {(int)code} {brut}");
}
async Task<string> AffaireDe(string demande) => await Val("SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", ("@n", demande));
async Task<string> Verrou(int affaire)
    => await Val("SELECT ISNULL(CONVERT(varchar(10), AFFRE_ID_UTLST_EN_COURS), 'libre') FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @a", ("@a", affaire));
async Task<int> Journal(string famille) => int.Parse(await Val("SELECT COUNT(*) FROM soc.Journal WHERE Famille = @f", ("@f", famille)), CultureInfo.InvariantCulture);

// ============================================================ TRA-006 : rechercher une affaire (avant tout deplacement)

Console.WriteLine("--- TRA-006 : rechercher une affaire et y rattacher une demande");
Exiger(await Ids(new(Affaire: "1")) == "1" && await Ids(new(Demande: "d2600000003")) == "3"
       && await Ids(new(Facture: "123")) == "1" && await Ids(new(Facture: "25-45")) == "3"
       && await Ids(new(Titre: "CHQ001")) == "1" && await Ids(new(Payeur: "dupont")) == "1"
       && await Ids(new(Titre: "CHQ001", Payeur: "Beta")) == "" && await Ids(new(Titre: "CHQ003", Payeur: "Beta")) == "1"
       && await Ids(new(Client: "alpha")) == "1" && await Ids(new(Client: "BETC")) == "3" && await Ids(new(Client: "GAMA")) == "11"
       && await Ids(new(Du: new DateOnly(2026, 3, 20), Au: new DateOnly(2026, 3, 25))) == "4,3"
       && await Ids(new(Client: "alpha", Du: new DateOnly(2026, 2, 1))) == "",
    $"TRA-006 CA01 : chaque critere trouve l'affaire (n° d'affaire, demande en minuscules, facture « 123 » -> « {aa}-000123 » et « 25-45 » -> « 25-000045 », " +
    "titre ET payeur du meme encaissement, client par facture, intervenant ou article, du/au jours compris) ; tous ensemble = ET");

var (c1, r1, _) = await Rechercher(new(Affaire: "1"));
var (_, r4, _) = await Rechercher(new(Affaire: "4"));
var (_, serie5, _) = await Rechercher(new(Du: new DateOnly(2025, 1, 1), Au: new DateOnly(2025, 12, 31), Plafond: 5));
var (_, serieDefaut, _) = await Rechercher(new(Du: new DateOnly(2025, 1, 1), Au: new DateOnly(2025, 12, 31)));
var (_, serieMin, _) = await Rechercher(new(Du: new DateOnly(2025, 1, 1), Au: new DateOnly(2025, 12, 31), Plafond: 0));
var a1 = r1?.Affaires.SingleOrDefault();
Exiger(c1 == HttpStatusCode.OK && a1 is { Libelle: "Affaire ALPHA", Solde: 90m, TenuePar: null } && a1.Creation == new DateTime(2026, 1, 10, 9, 0, 0)
       && a1.Demandes.SequenceEqual(["D2600000001"]) && a1.Factures.SequenceEqual([$"{aa}-000123"]) && r1!.Message == "1 affaire trouvée"
       && r4?.Affaires.SingleOrDefault() is { TenuePar: "MARTIN Paul" }
       && serie5?.Affaires.Length == 5 && serie5.Affaires[0].Id > serie5.Affaires[4].Id && serie5.Message == "5 affaires trouvées"
       && serieDefaut?.Affaires.Length == 12 && serieMin?.Affaires.Length == 1,
    $"TRA-006 CA02 : les colonnes de RECHAFF (n°, libelle, creation, solde {a1?.Solde} = ventilations 120 - articles 30, demandes, factures, qui la tient), " +
    "la plus recente d'abord, « N affaires trouvées », au plus 50 par defaut, plafond borne a 1..200");

var sansCritere = await Rechercher(new());
var lettres = await Rechercher(new(Affaire: "abc"));
var envers = await Rechercher(new(Du: new DateOnly(2026, 3, 2), Au: new DateOnly(2026, 3, 1)));
var (cRien, rien, _) = await Rechercher(new(Payeur: "personne"));
Exiger(sansCritere.Code == HttpStatusCode.UnprocessableEntity && Motif(sansCritere.Brut) == LectureAffaires.SansCritere
       && lettres.Code == HttpStatusCode.UnprocessableEntity && Motif(lettres.Brut) == "« abc » n'est pas un numéro d'affaire."
       && envers.Code == HttpStatusCode.UnprocessableEntity
       && cRien == HttpStatusCode.OK && rien is { Affaires.Length: 0, Message: LectureAffaires.Aucune },
    $"TRA-006 CA03 : sans critere, refus (« {Motif(sansCritere.Brut)} ») ; numero d'affaire illisible ou dates a l'envers refuses ; rien ne repond : « {rien?.Message} »");

// ---- Rattacher : les refus d'abord (rien d'ecrit), puis les gestes
var journalAvant = await Journal("demande");
var deja = await Rattacher("D2600000001", 1);
var avoir = await Rattacher("D2600000007", 3);
var tenue = await Rattacher("D2600000001", 4);
var absente = await Rattacher("D2699999999", 3);
var sansAffaire = await Rattacher("D2600000001", 999);
Exiger(deja.R is { Fait: false, Message: "La demande D2600000001 est déjà dans l'affaire sélectionnée" } && deja.Code == HttpStatusCode.UnprocessableEntity
       && avoir.R?.Message == RattachementAffaire.Avoir
       && tenue.R?.Message == "L'affaire sélectionnée est actuellement verrouillée par MARTIN Paul (PMAR)"
       && absente.R?.Message == "Demande introuvable dans la base du greffe (D2699999999)."
       && sansAffaire.R?.Message == "Affaire introuvable dans la base du greffe (999)."
       && await AffaireDe("D2600000001") == "1" && await AffaireDe("D2600000007") == "6" && await Journal("demande") == journalAvant,
    $"TRA-006 CA05 : refus de RIG v2, rien d'ecrit : deja dans l'affaire, demande d'avoir, affaire tenue (« {tenue.R?.Message} »), demande ou affaire absente");

var limiteCherche = await Rechercher(new(Affaire: "1"), Limite);
var limiteRattache = await Rattacher("D2600000002", 3, Limite);
Exiger(limiteCherche.Code == HttpStatusCode.Forbidden && Motif(limiteCherche.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'RECHAFF'."
       && limiteRattache.Code == HttpStatusCode.Forbidden && await AffaireDe("D2600000002") == "2",
    $"TRA-006 CA07 : sans la fonction RECHAFF, ni recherche ni rattachement (« {Motif(limiteRattache.Brut)} ») ; rien d'ecrit");

// LA CONTRE-EPREUVE ROUGE vise ce controle (voir docs/reconstruction/transverse-affaires.md) : la demande seule de son affaire emmene
// ses ventilations ; l'ancienne affaire est deverrouillee ; une demande parmi d'autres laisse les ventilations la ou elles sont.
await Sql("UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = 101 WHERE AFFRE_ID_AFFRE IN (2, 6)");
var deplace = await Rattacher("D2600000002", 3);
var deplaceParmi = await Rattacher("D2600000008", 3);
var relue = await Rechercher(new(Demande: "D2600000002"));
Exiger(deplace.Code == HttpStatusCode.OK
       && deplace.R is { Fait: true, Message: "Demande D2600000002 rattachée à l'affaire 3 (elle était dans l'affaire 2) ; 1 article suit, 1 ventilation suit." }
       && await AffaireDe("D2600000002") == "3"
       && await Val("SELECT ARTUT_ID_AFFRE FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = 'D2600000002'") == "3"
       && await Val("SELECT VENTI_ID_AFFRE FROM v2.VENTILATION WHERE VENTI_ID_VENTI = 2") == "3" && await Verrou(2) == "libre"
       && deplaceParmi.R is { Fait: true } && await AffaireDe("D2600000008") == "3"
       && await Val("SELECT VENTI_ID_AFFRE FROM v2.VENTILATION WHERE VENTI_ID_VENTI = 6") == "6" && await Verrou(6) == "libre"
       && await Journal("demande") == journalAvant + 2
       && relue.R?.Affaires.SingleOrDefault() is { Id: 3 } a3 && a3.Demandes.Contains("D2600000002") && a3.Solde == 50m - 25m - 10m,
    $"TRA-006 CA04 : rattachee (« {deplace.R?.Message} ») : la demande, ses articles et -- seule de son affaire -- ses ventilations passent a " +
    "l'affaire choisie, l'ancienne est deverrouillee, au journal ; parmi d'autres, les ventilations restent ; relue par une nouvelle recherche");

var compta = await Rattacher("D2600000001", 5, SansInpi);
var comptaSource = await Rattacher("D2600000006", 3, SansInpi);
var inpiOk = await Rattacher("D2600000001", 5);
Exiger(compta.Code == HttpStatusCode.UnprocessableEntity && compta.R?.Message == RattachementAffaire.Inpi && comptaSource.R?.Message == RattachementAffaire.Inpi
       && inpiOk.R is { Fait: true } && await AffaireDe("D2600000001") == "5" && await AffaireDe("D2600000006") == "5",
    "TRA-006 CA06 : une affaire liee a l'INPI (choisie ou quittee) ne se rejoint ni ne se quitte sans EXPCOMPTA (refus de frmFusion) ; avec, le rattachement passe");

// ============================================================ TRA-007 : liberer une affaire restee verrouillee

Console.WriteLine("--- TRA-007 : liberer une affaire restee verrouillee par un agent");
var v0 = await Verrouillees();
var lueParLimite = await Verrouillees(Limite);
Exiger(v0.Affaires.Select(a => a.Id).SequenceEqual([4, 7, 8]) && v0.Total == 3
       && v0.Affaires[1] is { Libelle: "Affaire ETA", TenuePar: "M. Paul MARTIN", Compte: "banc.second" } && v0.Affaires[1].Demandes.SequenceEqual(["D2600000009"])
       && v0.Affaires[2] is { TenuePar: "M. Agent BANC", Demandes.Length: 0 } && lueParLimite.Total == 3,
    "TRA-007 CA01 : les affaires tenues, par numero : qui les tient (« M. Paul MARTIN », son compte) et leurs demandes ; ni une affaire libre, ni une " +
    "affaire tenue par un compte que la V3 ne connait pas (9) ; la liste se lit sans fonction");

var refusLimite = await Liberer(["4"], Limite);
Exiger(refusLimite.Code == HttpStatusCode.Forbidden && Motif(refusLimite.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'LIBAFFAIRE'."
       && await Verrou(4) == "102",
    $"TRA-007 CA04 : sans la fonction LIBAFFAIRE, rien n'est libere (« {Motif(refusLimite.Brut)} »)");

var journalAffaire = await Journal("affaire");
var libere = await Liberer(["7"]);
var v1 = await Verrouillees();
Exiger(libere.Code == HttpStatusCode.OK && libere.R is { Fait: true, Message: "Affaire n° 7 libérée (elle était tenue par M. Paul MARTIN)." }
       && await Verrou(7) == "libre" && await Journal("affaire") == journalAffaire + 1 && v1.Affaires.Select(a => a.Id).SequenceEqual([4, 8]),
    $"TRA-007 CA02 : liberee (« {libere.R?.Message} ») : AFFRE_ID_UTLST_EN_COURS vide, au journal ; relue, elle sort de la liste");

var aucune = await Liberer([]);
var dejaLibre = await Liberer(["7"]);
var melange = await Liberer(["8", "7"]);
Exiger(aucune.Code == HttpStatusCode.UnprocessableEntity && aucune.R?.Message == "Aucune affaire n'est sélectionnée dans la liste."
       && dejaLibre.Code == HttpStatusCode.UnprocessableEntity && dejaLibre.R?.Message == "L'affaire n° 7 est déjà libre : relisez la liste."
       && melange.R is { Fait: true } && await Verrou(8) == "libre" && melange.R.Erreurs.Any(e => e.Id == "7"),
    "TRA-007 CA03 : aucune cochee ou deja libre : refus, rien d'ecrit ; une deja libre parmi d'autres : les autres sont liberees, elle est signalee");

// ============================================================ TRA-008 : chercher un dossier, une affaire ou une instance

Console.WriteLine("--- TRA-008 : chercher un dossier, une affaire ou une instance depuis n'importe quel ecran");
var parRole = await Trouver("2026CI00022");
var parRg = await Trouver("2026004395");
var parRoleEspace = await Trouver(" 2026 ci 00022 ");
Exiger(parRole is [{ Nature: NaturesTrouvees.Instance, Numero: "2026CI00022", Nom: "La SA MATEC HOLDING # LA SA 3C", AOuvrir: "2026CI00022" } i1]
       && i1.Detail == "Instance · RG 2026004395 · enrôlée le 06/04/2026"
       && parRg is [{ Numero: "2026CI00022" }] && parRoleEspace is [{ Numero: "2026CI00022" }],
    $"TRA-008 CA01 : un numero de role ou de repertoire general trouve l'instance (« {parRole.FirstOrDefault()?.Detail} »), espaces et casse ignores ; elle s'ouvre par son numero de role");

var parPc = await Trouver("2023RJ0021");
Exiger(parPc is [{ Nature: NaturesTrouvees.ProcedureCollective, Nom: "TRANSNORD SA", AOuvrir: "2023RJ0021", Detail: "Procédure collective · ouverte le 02/05/2023" }],
    "TRA-008 CA02 : un numero de procedure collective la trouve ; elle s'ouvre par son numero");

var aff10 = await Trouver("10");
var aff11 = await Trouver("11");
var aff12 = await Trouver("12");
var aff4 = await Trouver("4");
Exiger(aff10 is [{ Nature: NaturesTrouvees.Affaire, Numero: "10", Nom: "Affaire KAPPA", AOuvrir: "2026CI00022" }]
       && aff11 is [{ AOuvrir: "2020B00011" }] && aff12 is [{ AOuvrir: null, Detail: "Affaire · sans demande" }]
       && aff4 is [{ Detail: "Affaire · demandes D2600000005 · verrouillée par MARTIN Paul" }],
    $"TRA-008 CA03 : un numero d'affaire la trouve (« {aff4.FirstOrDefault()?.Detail} ») ; elle s'ouvre par son instance, sinon par le dossier de sa demande, sinon rien");

var parNom = await Trouver("matec");
var pcParNom = await Trouver("transnord");
var serie = await Trouver("SERIE instance");
var court = await Trouver("a");
var deux = await Trouver("MA");
Exiger(parNom is [{ Numero: "2026CI00022" }] && pcParNom is [{ Nature: NaturesTrouvees.ProcedureCollective }]
       && serie.Length == LectureAffaires.ParNature && serie.All(e => e.Nature == NaturesTrouvees.Instance)
       && court.Length == 0 && deux.Length == 0,
    $"TRA-008 CA04 : a partir de trois caracteres, le nom trouve instances et procedures ({serie.Length} au plus par nature) ; un ou deux caracteres : par numero seulement");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseAffairesCheck : VERT" : $"TransverseAffairesCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;
