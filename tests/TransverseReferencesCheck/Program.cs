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
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.References;

// Banc du LOT 4 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 18/12/2026) :
// TRA-022 (tenir les listes de reference communes a tous les domaines), TRA-023 (saisir une adresse et une identite avec les listes
// postales et d'etat civil), TRA-024 (creer un code judiciaire en reprenant un code existant), SED-019 (reprendre les referentiels communs
// que lisent les editions et les statistiques).
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet n'est pas sur ce poste, decision du chef du plan) :
// « a recaler sur le carnet », liste dans docs/reconstruction/transverse-references.md. Un controle par critere, qui cite son id ; tout
// refus a son jumeau accepte. TRA-023 CA06 (le composant de saisie) est prouve par web/src/composants/SaisieAdresse.test.tsx.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie. Toutes les
// migrations du depot y sont jouees ; c'est a la fois la base commune (catalogue, comptes) et la base V3 du greffe T001 du catalogue. Les
// tables v2.* sont creees aux types des classes generees de RIG v2 (D:\RigApplication\Source\Outils\DLL\RigBaseGreffe\GREFFE\<TABLE>.cs),
// avec les seules colonnes que la V3 lit et les NOT NULL de RIG v2 qu'elle ecrit.
// LES REFERENTIELS AU MODELE CIBLE (lot 40, 22/12/2026) : civilites, pays, nationalites, types de voie, departements et communes sont lus dans
// ref.* (REF-002). Leurs lignes V2 passent par le vrai moteur d'import (tests/Communs/ImportReferentiels.cs, decision du lot 30), puis leurs
// copies v2.* sont retirees : une lecture restee sur le schema v2 ne trouverait plus rien. Les etats de PC et les types de depot AJMJ, sans
// table neuve, restent dans v2.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T001";
const string Agent = @"AMITEL\banc.agent";      // BANC Agent, IdV2 101, role BANC (GTABREF), pas d'Amitel
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe, IdV2 104, role LIMITE (aucune fonction)
const string Amitel = @"AMITEL\banc.amitel";    // SUPPORT Amitel, IdV2 105, role BANC, agent d'Amitel
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

await using var b = await BaseJetable.CreerAsync("TransverseReferencesCheck");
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

// ============================================================ 0. LA BASE : comptes, fonction GTABREF, tables de reference de RIG v2

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'EXPL', N'Exploitation');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseReferences'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, 0, v.Amitel
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT', 0), (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD', 0),
                 (105, 'banc.amitel', 'SUPPORT', 'Amitel', 'SAMI', 1)) AS v (IdV2, Compte, Nom, Prenom, Abrege, Amitel)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows = 'banc.limite' THEN 'LIMITE' ELSE 'BANC' END FROM soc.Compte;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
    SELECT 'GTABREF', N'Gestionnaire de tables de référence', 'DLL' WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'GTABREF');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'GTABREF');

    CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY, R_CIVILITE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_CIVILITE_ABREGE_EDIT varchar(5) NOT NULL, R_CIVILITE_SIMPLIFIE_EDIT varchar(35) NOT NULL, R_CIVILITE_DEVELOPPE_EDIT varchar(70) NULL,
        R_CIVILITE_DATE_MODIF datetime NULL, R_CIVILITE_AUTEUR_MODIF varchar(50) NULL, R_CIVILITE_UTILISABLE_SAISIE bit NOT NULL);
    INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_LIBELLE_ECRAN, R_CIVILITE_ABREGE_EDIT, R_CIVILITE_SIMPLIFIE_EDIT, R_CIVILITE_DEVELOPPE_EDIT,
                             R_CIVILITE_UTILISABLE_SAISIE) VALUES
        ('M', N'Monsieur', 'M.', N'Monsieur', N'Monsieur', 1), ('MME', N'Madame', 'Mme', N'Madame', N'Madame', 1),
        ('MLLE', N'Mademoiselle', 'Mlle', N'Mademoiselle', NULL, 0), ('ME', N'Maître', 'Me', N'Maître', N'Maître', 1);
    -- R_PAYS_ABREGE_FRANCAIS n'est pas dans le jeu : l'import ne le reprend pas (vide dans RIG_DEV ; ReglesReferentiels.cs, PAYS).
    CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_PAYS_LIBELLE_ECRAN varchar(32) NOT NULL, R_PAYS_SIMPLIFIE_EDIT varchar(32) NULL,
        R_PAYS_UTILISABLE_SAISIE bit NOT NULL, R_PAYS_MAJUSCULE_SANS_ACCENT varchar(200) NULL, R_PAYS_DEVELOPPE_EDIT varchar(70) NULL);
    INSERT INTO v2.PAYS VALUES ('FRA', N'France', N'France', 1, 'FRANCE', N'la France'), ('BEL', N'Belgique', N'Belgique', 1, 'BELGIQUE', N'la Belgique'),
        ('ESP', N'Espagne', N'Espagne', 1, 'ESPAGNE', N'l''Espagne'), ('DDR', N'Allemagne de l''Est', NULL, 0, NULL, NULL);
    CREATE TABLE v2.NATIONALITE (R_NATIONALIT_VALEUR varchar(35) NOT NULL PRIMARY KEY, R_NATIONALIT_LIBELLE_ECRAN varchar(35) NULL,
        R_NATIONALIT_SIMPLIFIE_EDIT varchar(35) NULL, R_NATIONALIT_UTILISABLE_SAISIE bit NOT NULL, R_NATIONALIT_DEVELOPPE_EDIT varchar(70) NULL,
        R_NATIONALIT_LIBELLE_1MAJ varchar(250) NULL);
    INSERT INTO v2.NATIONALITE VALUES ('FRANCAISE', N'Française', N'française', 1, N'de nationalité française', N'Française'),
        ('BELGE', N'Belge', N'belge', 1, NULL, N'Belge'), ('SOVIETIQUE', N'Soviétique', NULL, 0, NULL, NULL);
    CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPEVOIE_ABREGE_EDIT varchar(5) NULL, R_TYPEVOIE_SIMPLIFIE_EDIT varchar(35) NULL, R_TYPEVOIE_DEVELOPPE_EDIT varchar(70) NULL,
        R_TYPEVOIE_DATE_MODIF datetime NULL, R_TYPEVOIE_AUTEUR_MODIF varchar(50) NULL, R_TYPEVOIE_UTILISABLE_SAISIE bit NOT NULL);
    INSERT INTO v2.TYPE_VOIE (R_TYPEVOIE_VALEUR, R_TYPEVOIE_LIBELLE_ECRAN, R_TYPEVOIE_ABREGE_EDIT, R_TYPEVOIE_SIMPLIFIE_EDIT, R_TYPEVOIE_DEVELOPPE_EDIT,
                              R_TYPEVOIE_UTILISABLE_SAISIE) VALUES
        ('RUE', N'Rue', 'R', N'rue', N'rue', 1), ('AV', N'Avenue', 'AV', N'avenue', N'avenue', 1), ('BD', N'Boulevard', 'BD', N'boulevard', N'boulevard', 1),
        ('IMP', N'Impasse', 'IMP', N'impasse', NULL, 0);
    CREATE TABLE v2.PC_ETAT (R_PCETAT_VALEUR varchar(20) NOT NULL PRIMARY KEY, R_PCETAT_LIBELLE_ECRAN varchar(200) NOT NULL,
        R_PCETAT_OUVERTURE bit NOT NULL DEFAULT 0, R_PCETAT_CLOTURE bit NOT NULL, R_PCETAT_MODALITE_REGIME varchar(1) NULL,
        R_PCETAT_MODALITE_PA varchar(1) NULL, R_PCETAT_MODALITE_AJ varchar(1) NULL, R_PCETAT_REGIME_PC_STATS varchar(10) NULL,
        R_PCETAT_CODE_PROC varchar(40) NULL, R_PCETAT_RESOLUTION_PLAN bit NOT NULL DEFAULT 0, R_PCETAT_MAJ_PC bit NOT NULL DEFAULT 1,
        R_PCETAT_AUD_FUTURE bit NOT NULL DEFAULT 0, R_PCETAT_CODE_CLOTURE varchar(5) NULL, R_PCETAT_CONVERSION_LJ bit NOT NULL DEFAULT 0,
        R_PCETAT_EXTENSION bit NOT NULL DEFAULT 0, R_PCETAT_ASAUVER bit NOT NULL DEFAULT 1, R_PCETAT_UTILISABLE_SAISIE bit NOT NULL DEFAULT 1);
    INSERT INTO v2.PC_ETAT (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_MODALITE_REGIME, R_PCETAT_MODALITE_PA,
                            R_PCETAT_MODALITE_AJ, R_PCETAT_REGIME_PC_STATS, R_PCETAT_CODE_PROC, R_PCETAT_RESOLUTION_PLAN, R_PCETAT_MAJ_PC,
                            R_PCETAT_AUD_FUTURE, R_PCETAT_CODE_CLOTURE, R_PCETAT_ASAUVER, R_PCETAT_UTILISABLE_SAISIE) VALUES
        ('ORJ', N'Ouverture redressement judiciaire', 1, 0, 'G', 'S', 'A', 'RJ', 'PROC_RJ', 1, 1, 1, NULL, 0, 1),
        ('LJ', N'Liquidation judiciaire', 0, 0, 'G', NULL, NULL, 'LJ', 'PROC_LJ', 0, 1, 0, NULL, 1, 1),
        ('CLO', N'Clôture pour extinction du passif', 0, 1, NULL, NULL, NULL, 'CLOT', NULL, 0, 1, 0, NULL, 1, 1),
        ('ANC', N'Ancien état', 0, 0, NULL, NULL, NULL, NULL, NULL, 0, 1, 0, NULL, 1, 0);
    CREATE TABLE v2.PC_ETAT_HISTO (PETHT_ID_PETHT int IDENTITY NOT NULL PRIMARY KEY, PETHT_ID_PRCLL int NOT NULL, PETHT_DATE_CREATION datetime NOT NULL,
        PETHT_PCETAT varchar(20) NOT NULL, PETHT_DATE datetime NULL);
    INSERT INTO v2.PC_ETAT_HISTO (PETHT_ID_PRCLL, PETHT_DATE_CREATION, PETHT_PCETAT) VALUES (1, '20260301', 'LJ');
    CREATE TABLE v2.PC_ETAT_SUIVANT (PETSV_ID_PETSV int NOT NULL PRIMARY KEY, PETSV_AVANT varchar(20) NOT NULL, PETSV_APRES varchar(20) NOT NULL,
        PETSV_PAR_DEFAUT bit NOT NULL DEFAULT 0);
    INSERT INTO v2.PC_ETAT_SUIVANT (PETSV_ID_PETSV, PETSV_AVANT, PETSV_APRES) VALUES (1, 'ORJ', 'LJ'), (2, 'ORJ', 'CLO'), (3, 'ANC', 'LJ');
    CREATE TABLE v2.PC_ETAT_DJ_EP (PETDJ_ID_PETDJ int NOT NULL PRIMARY KEY, PETDJ_ETAT varchar(20) NOT NULL);
    INSERT INTO v2.PC_ETAT_DJ_EP VALUES (1, 'ANC'), (2, 'ORJ');
    CREATE TABLE v2.PC_ETAT_SAISIE (PETSA_ID_PETSA int NOT NULL PRIMARY KEY, PETSA_ETAT varchar(20) NOT NULL, PETSA_NUM_ORDRE smallint NOT NULL,
        PETSA_TYPE_SAISIE varchar(10) NOT NULL);
    INSERT INTO v2.PC_ETAT_SAISIE VALUES (1, 'ORJ', 1, 'ZONE');
    CREATE TABLE v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT (CFECAJTD_VALEUR varchar(10) NOT NULL PRIMARY KEY, CFECAJTD_LIBELLE_ECRAN varchar(500) NOT NULL,
        CFECAJTD_UTILISABLE_SAISIE bit NOT NULL DEFAULT 1, CFECAJTD_CODE_EVE_PRO varchar(10) NULL, CFECAJTD_DATE_CREATION datetime NOT NULL,
        CFECAJTD_AUTEUR_CREATION varchar(255) NOT NULL);
    INSERT INTO v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT VALUES ('RAP', N'Rapport du mandataire', 1, NULL, '20250101', 'AMITEL');
    """);
// Les listes communes au modele cible : le vrai import les verse dans ref.*, puis les copies v2.* sont retirees.
await ImportReferentiels.ImporterAsync(b.Connexion, "CIVILITE", "PAYS", "NATIONALITE", "TYPE_VOIE");
await Sql("DROP TABLE v2.CIVILITE, v2.PAYS, v2.NATIONALITE, v2.TYPE_VOIE;");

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
    var req = new HttpRequestMessage(HttpMethod.Post, RoutesReferences.Pour(route, Greffe)) { Content = JsonContent.Create(corps) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
async Task<ListeReference> Liste(ListeDemandee q, string compte = Agent)
{
    var (code, l, brut) = await Poster<ListeReference>(RoutesReferences.Liste, q, compte);
    return code == HttpStatusCode.OK && l is not null ? l : throw new InvalidOperationException($"liste {q.Liste} : {(int)code} {brut}");
}
async Task<CommunesTrouvees> Communes(CommunesDemandees q)
{
    var (code, c, brut) = await Poster<CommunesTrouvees>(RoutesReferences.Communes, q);
    return code == HttpStatusCode.OK && c is not null ? c : throw new InvalidOperationException($"communes : {(int)code} {brut}");
}
async Task<AdresseControlee> Controler(AdresseSaisie? a, IdentiteSaisie? i = null, bool ressort = false)
{
    var (code, c, brut) = await Poster<AdresseControlee>(RoutesReferences.Controler, new SaisieAdresseIdentite(a, i, ressort));
    return code == HttpStatusCode.OK && c is not null ? c : throw new InvalidOperationException($"controle : {(int)code} {brut}");
}
async Task<(HttpStatusCode Code, ReferenceTenue? R, string Brut)> Tenir(ValeurATenir q, string compte = Agent)
    => await Poster<ReferenceTenue>(RoutesReferences.Tenir, q, compte);
async Task<(HttpStatusCode Code, ReferenceTenue? R, string Brut)> Dupliquer(CodeADupliquer q, string compte = Agent)
    => await Poster<ReferenceTenue>(RoutesReferences.Dupliquer, q, compte);
string Motif(string brut)
{
    try
    {
        var racineJson = JsonDocument.Parse(brut).RootElement;
        return racineJson.TryGetProperty("motif", out var m) ? m.GetString() ?? "" : racineJson.GetProperty("message").GetString() ?? "";
    }
    catch { return brut; }
}
string Codes(ListeReference l) => string.Join(",", l.Valeurs.Select(v => v.Code));
string Erreurs(AdresseControlee c) => string.Join(" | ", c.Erreurs.Select(e => $"{e.Champ}: {e.Message}"));
async Task<int> Journal(string idObjet, string verbe)
    => int.Parse(await Val("SELECT COUNT(*) FROM soc.Journal WHERE IdObjet = @i AND Verbe = @v AND Famille = 'reglage'", ("@i", idObjet), ("@v", verbe)),
                 CultureInfo.InvariantCulture);
async Task<string> Ligne(string table, string colonnes, string cle, string valeur)
    => await Val($"SELECT CONCAT_WS('|', {colonnes}, NULL) FROM v2.{table} WHERE {cle} = @v", ("@v", valeur));

// ============================================================ SED-019 (reprise) : joue d'abord, avant que DEPARTEMENT ne soit importe

Console.WriteLine("--- SED-019 : les referentiels communs repris dans la base du greffe");
var (codeCat, catalogue, brutCat) = await Poster<CatalogueReferentiels>(RoutesReferences.Catalogue, null);
var departementsAvant = await Liste(new ListeDemandee(ListesReference.Departements));
Exiger(codeCat == HttpStatusCode.OK && catalogue is not null && catalogue.Listes.Length == 7
       && catalogue.Listes.Single(l => l.Liste == ListesReference.Departements) is { Repris: false, Valeurs: 0, Table: "DEPARTEMENT" }
       && departementsAvant is { Valeurs.Length: 0, Message: { } m0 } && m0 == "La liste « Départements » (DEPARTEMENT) n'est pas reprise dans la base de ce greffe.",
    $"SED-019 CA03 : une liste que l'import n'a pas reprise dans la base du greffe (ref.Departement vide) est dite « non reprise » par le catalogue et par la liste, sans erreur ({brutCat[..Math.Min(brutCat.Length, 120)]})");
// Les departements, et les communes qui les visent (ref.Commune.Departement), passent ensemble par l'import ; leurs copies v2.* sont retirees.
await Sql("""
    CREATE TABLE v2.DEPARTEMENT (R_DEPARTEMEN_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_DEPARTEMEN_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_DEPARTEMEN_SYNONYME varchar(3) NOT NULL, R_DEPARTEMEN_NOM_MAJUSCULE varchar(35) NOT NULL, R_DEPARTEMEN_NOM_MINUSCULE varchar(35) NOT NULL,
        R_DEPARTEMEN_UTILISABLE_SAISIE bit NOT NULL);
    INSERT INTO v2.DEPARTEMENT VALUES ('51', N'Marne', '51', 'MARNE', N'Marne', 1), ('75', N'Paris', '75', 'PARIS', N'Paris', 1),
        ('93', N'Seine-Saint-Denis', '93', 'SEINE-SAINT-DENIS', N'Seine-Saint-Denis', 1), ('974', N'La Réunion', '974', 'LA REUNION', N'La Réunion', 1),
        ('20', N'Corse', '20', 'CORSE', N'Corse', 0);
    CREATE TABLE v2.COMMUNE (R_COMMUNE_ID_COMMN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, R_COMMUNE_COMMUNE varchar(50) NULL,
        R_COMMUNE_COMMUNE_MAJ varchar(50) NULL, R_COMMUNE_CODE_POSTAL varchar(6) NOT NULL, R_COMMUNE_CODE_GREFFE varchar(4) NOT NULL,
        R_COMMUNE_CODE_INSEE varchar(6) NOT NULL, R_COMMUNE_CODE_PERIME bit NOT NULL, R_COMMUNE_DEPARTEMENT varchar(3) NULL);
    INSERT INTO v2.COMMUNE (R_COMMUNE_COMMUNE, R_COMMUNE_COMMUNE_MAJ, R_COMMUNE_CODE_POSTAL, R_COMMUNE_CODE_GREFFE, R_COMMUNE_CODE_INSEE,
                            R_COMMUNE_CODE_PERIME, R_COMMUNE_DEPARTEMENT) VALUES
        (N'Reims', 'REIMS', '51100', 'T001', '51454', 0, '51'), (N'Reims', 'REIMS', '51100', 'T001', '51454', 0, '51'),
        (N'Tinqueux', 'TINQUEUX', '51430', 'T001', '51573', 0, '51'), (N'Bezannes', 'BEZANNES', '51430', 'T001', '51058', 0, '51'),
        (N'Saint-Brice-Courcelles', 'SAINT-BRICE-COURCELLES', '51370', 'T001', '51486', 0, '51'),
        (N'Épernay', 'EPERNAY', '51200', 'X512', '51230', 0, '51'), (N'Ancienne commune', 'ANCIENNE COMMUNE', '51100', 'T001', '51999', 1, '51'),
        (N'Saint-Denis', 'SAINT-DENIS', '93200', 'X930', '93066', 0, '93'), (N'Saint-Denis', 'SAINT-DENIS', '97400', 'X974', '97411', 0, '974');
    """);
await ImportReferentiels.ImporterAsync(b.Connexion, "DEPARTEMENT", "COMMUNE");
await Sql("DROP TABLE v2.DEPARTEMENT, v2.COMMUNE;");
(_, catalogue, _) = await Poster<CatalogueReferentiels>(RoutesReferences.Catalogue, null);
var repris = catalogue!.Listes.ToDictionary(l => l.Liste);
Exiger(repris[ListesReference.Departements] is { Repris: true, Valeurs: 5, Saisissables: 4 }
       && repris[ListesReference.Civilites] is { Repris: true, Valeurs: 4, Saisissables: 3, Tenue: "équipe Amitel", Table: "CIVILITE" }
       && repris[ListesReference.EtatsPc] is { Valeurs: 4, Tenue: "greffe" } && repris[ListesReference.TypesDepotAjmj].Tenue == "greffe, en modification seule",
    "SED-019 CA03 (jumeau) : une fois la table reprise, le catalogue la dit reprise avec ses valeurs, ses valeurs saisissables et qui la tient");
var (codeCatLimite, _, _) = await Poster<CatalogueReferentiels>(RoutesReferences.Catalogue, null, Limite);
var (codeCatInconnu, _, _) = await Poster<CatalogueReferentiels>(RoutesReferences.Catalogue, null, @"AMITEL\personne");
Exiger(codeCatLimite == HttpStatusCode.OK && codeCatInconnu is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
    $"SED-019 CA03 : le catalogue se lit sans fonction ({(int)codeCatLimite}) ; un compte inconnu du greffe est refuse ({(int)codeCatInconnu})");

// ============================================================ TRA-022 : tenir les listes de reference communes

Console.WriteLine("--- TRA-022 : tenir les listes de reference communes a tous les domaines");
var civilitesSaisie = await Liste(new ListeDemandee(ListesReference.Civilites));
var paysSaisie = await Liste(new ListeDemandee(ListesReference.Pays));
Exiger(Codes(civilitesSaisie) == "MME,ME,M" && civilitesSaisie.Valeurs.All(v => v.Saisissable && v.Affichage == v.Libelle)
       && Codes(paysSaisie) == "BEL,ESP,FRA" && civilitesSaisie.Libelle == "Civilités",
    $"TRA-022 CA01 : en saisie, une liste ne porte que ses valeurs utilisables en saisie, par libelle (RigChargerPays) : civilites {Codes(civilitesSaisie)}, pays {Codes(paysSaisie)}");
var civilitesTenue = await Liste(new ListeDemandee(ListesReference.Civilites, AvecNonSaisissables: true), Limite);
Exiger(Codes(civilitesTenue) == "M,ME,MLLE,MME"
       && civilitesTenue.Valeurs.Single(v => v.Code == "MLLE") is { Saisissable: false, Affichage: "(! Non saisissable) Mademoiselle" },
    $"TRA-022 CA01 (jumeau) : pour la tenir, toutes ses valeurs, par code, la non saisissable marquee « (! Non saisissable) » comme RIG v2 ({Codes(civilitesTenue)})");
var maitre = await Liste(new ListeDemandee(ListesReference.Civilites, "maitre"));
var parCode = await Liste(new ListeDemandee(ListesReference.TypesVoie, "av", AvecNonSaisissables: true));
var (codeInconnue, _, brutInconnue) = await Poster<ListeReference>(RoutesReferences.Liste, new ListeDemandee("codesActes"));
Exiger(Codes(maitre) == "ME" && Codes(parCode) == "AV" && codeInconnue == HttpStatusCode.BadRequest && Motif(brutInconnue).StartsWith("« codesActes » n'est pas une liste", StringComparison.Ordinal),
    $"TRA-022 CA02 : la recherche lit le code et le libelle sans casse ni accents (« maitre » : {Codes(maitre)} ; « av » : {Codes(parCode)}) ; une liste inconnue est refusee (« {Motif(brutInconnue)} »)");

var refusLimite = await Tenir(new ValeurATenir(ListesReference.TypesDepotAjmj, "RAP", Saisissable: false), Limite);
var ajmj = await Tenir(new ValeurATenir(ListesReference.TypesDepotAjmj, "RAP", Saisissable: false));
Exiger(refusLimite.Code == HttpStatusCode.Forbidden && Motif(refusLimite.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'GTABREF'."
       && ajmj.Code == HttpStatusCode.OK && ajmj.R is { Fait: true, Valeur.Saisissable: false }
       && await Ligne("DEMAT_CFEC_AJMJ_TYPE_DEPOT", "CFECAJTD_UTILISABLE_SAISIE", "CFECAJTD_VALEUR", "RAP") == "0"
       && await Journal("DEMAT_CFEC_AJMJ_TYPE_DEPOT|RAP", "a modifie") == 1,
    $"TRA-022 CA03 : tenir une liste exige la fonction GTABREF (« {Motif(refusLimite.Brut)} ») ; avec elle, « utilisable en saisie » d'un type de depot AJMJ se modifie, au journal des gestes");
var libelleAjmj = await Tenir(new ValeurATenir(ListesReference.TypesDepotAjmj, "RAP", Libelle: "Rapport"));
var libelleAjmjAmitel = await Tenir(new ValeurATenir(ListesReference.TypesDepotAjmj, "RAP", Libelle: "Rapport du mandataire judiciaire"), Amitel);
Exiger(libelleAjmj.Code == HttpStatusCode.UnprocessableEntity && libelleAjmj.R?.Message == "Le libellé d'un type de dépôt AJMJ ne se modifie que par l'équipe Amitel : RIG v2 le montre en lecture seule."
       && libelleAjmjAmitel.R is { Fait: true, Valeur.Libelle: "Rapport du mandataire judiciaire" },
    $"TRA-022 CA03 : le libelle d'un type de depot AJMJ, equipe Amitel seule (« {libelleAjmj.R?.Message} ») ; un agent d'Amitel le modifie");

var civiliteGreffe = await Tenir(new ValeurATenir(ListesReference.Civilites, "MLLE", Saisissable: true));
var civiliteAmitel = await Tenir(new ValeurATenir(ListesReference.Civilites, "MLLE", Libelle: "Mademoiselle (ancienne)", Saisissable: true), Amitel);
// L'historique d'une liste de ref : sa ligne au journal des gestes, avec l'auteur et la date (ses colonnes R_*_DATE_MODIF / _AUTEUR_MODIF de
// RIG v2 ne sont pas reprises : EcartsDeListe.Suivi).
var historique = await Val("SELECT CONCAT_WS('|', Agent, CONVERT(varchar(10), Instant, 23)) FROM soc.Journal WHERE IdObjet = 'CIVILITE|MLLE' AND Verbe = 'a modifie'");
var libelleRef = await Val("SELECT CONCAT_WS('|', Libelle, CONVERT(int, EstActif)) FROM ref.Civilite WHERE Code = 'MLLE'");
Exiger(civiliteGreffe.Code == HttpStatusCode.UnprocessableEntity
       && civiliteGreffe.R?.Message == "La liste « Civilités » est commune à tous les greffes : seule l'équipe Amitel la tient (RIG v2 ne l'ouvre dans aucun écran du greffe)."
       && civiliteAmitel.R is { Fait: true, Valeur: { Saisissable: true, Libelle: "Mademoiselle (ancienne)", Affichage: "Mademoiselle (ancienne)" } }
       && historique.Contains("SUPPORT", StringComparison.OrdinalIgnoreCase) && historique.EndsWith($"|{DateTime.UtcNow:yyyy-MM-dd}", StringComparison.Ordinal)
       && libelleRef == "Mademoiselle (ancienne)|1" && await Journal("CIVILITE|MLLE", "a modifie") == 1,
    $"TRA-022 CA04 : une liste commune a tous les greffes ne se tient que par l'equipe Amitel (« {civiliteGreffe.R?.Message} ») ; un agent d'Amitel la modifie dans ref.Civilite ({libelleRef}), avec la date et l'auteur de la modification ({historique})");

var rien = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Libelle: "Liquidation judiciaire"));
var introuvable = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "XX"));
var libelleVide = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Libelle: ""));
var libelleLong = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Libelle: new string('L', 201)));
var renomme = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Libelle: "Liquidation judiciaire simplifiée", Saisissable: false));
Exiger(rien.R?.Message == "Rien à enregistrer : aucune valeur ne change." && introuvable.R?.Message == "Code introuvable dans la liste « États de la procédure collective » du greffe (XX)."
       && libelleVide.R?.Message == "« Libellé » est obligatoire." && libelleLong.R?.Message == "« Libellé » : 200 caractères au plus."
       && renomme.R is { Fait: true, Valeur: { Libelle: "Liquidation judiciaire simplifiée", Saisissable: false } },
    $"TRA-022 CA05 : modifier un code judiciaire : rien qui change, code introuvable, libelle vide ou trop long sont refuses ({rien.R?.Message} / {libelleVide.R?.Message} / {libelleLong.R?.Message}) ; le jumeau est enregistre");

var cree = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "RS", Libelle: "Redressement simplifié", Creer: true));
var deja = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Libelle: "Doublon", Creer: true));
var long21 = await Tenir(new ValeurATenir(ListesReference.EtatsPc, new string('C', 21), Libelle: "Trop long", Creer: true));
var sansCode = await Tenir(new ValeurATenir(ListesReference.EtatsPc, " ", Libelle: "Sans code", Creer: true));
var creePays = await Tenir(new ValeurATenir(ListesReference.Pays, "ITA", Libelle: "Italie", Creer: true), Amitel);
var creeAjmj = await Tenir(new ValeurATenir(ListesReference.TypesDepotAjmj, "NEW", Libelle: "Nouveau", Creer: true));
Exiger(cree.R is { Fait: true, Valeur: { Code: "RS", Saisissable: true } }
       && await Ligne("PC_ETAT", "R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_MAJ_PC, R_PCETAT_ASAUVER", "R_PCETAT_VALEUR", "RS") == "0|0|1|1"
       && await Journal("PC_ETAT|RS", "a cree") == 1
       && deja.R?.Message == "Un enregistrement nommé LJ existe déjà. Il n'est pas possible de créer un nouvel enregistrement avec ce nom."
       && long21.R?.Message == "Longueur champ \"Valeur\" trop grande (20 max)." && sansCode.R?.Message == "« Code » est obligatoire."
       && creePays.R?.Message == "RIG v2 ne crée pas de valeur dans « Pays » : la table s'ouvre sans « Nouvel enregistrement »."
       && creeAjmj.Code == HttpStatusCode.UnprocessableEntity,
    $"TRA-022 CA05 : un etat de procedure collective se cree (PC_ETAT.CreateEtat : ouverture et cloture faux, MAJ et a sauver vrais) ; un code deja porte, trop long ou vide, et une creation dans une liste que RIG v2 n'ouvre pas en creation, refuses ({deja.R?.Message})");

var supprLj = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "LJ", Supprimer: true));
var supprClo = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "CLO", Supprimer: true));
var supprAnc = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "ANC", Supprimer: true));
var supprPays = await Tenir(new ValeurATenir(ListesReference.Pays, "DDR", Supprimer: true), Amitel);
Exiger(supprLj.R?.Message == "La suppression de l'enregistrement courant a échoué. Le code LJ est utilisé dans l'historique des états de procédures collectives (1 ligne(s) PC_ETAT_HISTO)."
       && supprClo.R?.Message?.Contains("comme état suivant d'un autre état", StringComparison.Ordinal) == true
       && supprAnc.R is { Fait: true, Message: "États de la procédure collective ANC supprimé, avec 1 × PC_ETAT_SUIVANT, 1 × PC_ETAT_DJ_EP." }
       && await Val("SELECT COUNT(*) FROM v2.PC_ETAT WHERE R_PCETAT_VALEUR IN ('ANC', 'LJ', 'CLO')") == "2"
       && await Journal("PC_ETAT|ANC", "a supprime") == 1
       && supprPays.R?.Message == "RIG v2 ne supprime pas de valeur de « Pays » : la table s'ouvre sans « Supprimer ».",
    $"TRA-022 CA06 : un code judiciaire cite ailleurs ne se supprime pas (message de RIG v2 et la citation : {supprLj.R?.Message}) ; un code libre se supprime avec ses collections liees ({supprAnc.R?.Message})");

// ============================================================ TRA-023 : la liste postale et le controle d'une adresse, d'une identite

Console.WriteLine("--- TRA-023 : saisir une adresse et une identite avec les listes postales et d'etat civil");
var c51 = await Communes(new CommunesDemandees("51"));
var c51430 = await Communes(new CommunesDemandees("51430"));
Exiger(string.Join(",", c51.Communes.Select(c => c.Affichage)) == "BEZANNES (51430),EPERNAY (51200),REIMS (51100),SAINT-BRICE-COURCELLES (51370),TINQUEUX (51430)"
       && c51.Communes.Single(c => c.Nom == "REIMS") is { Insee: "51454", Departement: "51", CodePostal: "51100" }
       && string.Join(",", c51430.Communes.Select(c => c.Nom)) == "BEZANNES,TINQUEUX",
    $"TRA-023 CA01 : la liste postale porte les communes dont le code postal commence par la saisie, sans doublon ni commune perimee, par nom, « NOM (CP) » ({string.Join(", ", c51.Communes.Select(c => c.Affichage))})");
var c5 = await Communes(new CommunesDemandees("5"));
var cBel = await Communes(new CommunesDemandees("1000", "BEL"));
var cRessort = await Communes(new CommunesDemandees("51", RessortSeulement: true));
var cAucune = await Communes(new CommunesDemandees("99"));
Exiger(c5 is { Communes.Length: 0, Message: "Saisissez au moins les deux premiers chiffres du code postal." }
       && cBel is { Communes.Length: 0, Message: "La liste postale ne couvre que la France : saisissez la commune." }
       && !cRessort.Communes.Any(c => c.Nom == "EPERNAY") && cRessort.Communes.Length == 4
       && cAucune is { Communes.Length: 0, Message: "Aucune commune pour le code postal 99." },
    $"TRA-023 CA01 : un seul chiffre ou un pays etranger n'ont pas de liste postale ; au ressort du greffe seul, Epernay (autre greffe) n'y est pas ({cRessort.Communes.Length})");

var bonne = await Controler(new AdresseSaisie(Numero: "12", TypeVoie: "rue", Voie: "de Vesle", CodePostal: "51100", Commune: "reims"));
Exiger(bonne is { Valide: true, CodeInsee: "51454", Adresse: { Pays: "FRA", Commune: "REIMS", TypeVoie: "RUE", CodePostal: "51100" } }
       && string.Join(" / ", bonne.Lignes) == "12 Rue de Vesle / 51100 REIMS",
    $"TRA-023 CA02 : une adresse francaise prise dans la liste postale : pays France par defaut, commune en majuscules et son code INSEE, type de voie pris dans sa liste, lignes comme RIG v2 les imprime ({string.Join(" / ", bonne.Lignes)} ; {Erreurs(bonne)})");
var horsListe = await Controler(new AdresseSaisie(Voie: "Rue de Vesle", CodePostal: "51100", Commune: "TINQUEUX"));
var cpCourt = await Controler(new AdresseSaisie(Voie: "Rue de Vesle", CodePostal: "5110", Commune: "REIMS"));
var sansCp = await Controler(new AdresseSaisie(Voie: "Rue de Vesle", Commune: "REIMS"));
var sansVoie = await Controler(new AdresseSaisie(Numero: "12", CodePostal: "51100", Commune: "REIMS"));
var typeHors = await Controler(new AdresseSaisie(TypeVoie: "IMP", Voie: "des Lilas", CodePostal: "51100", Commune: "REIMS"));
var paysHors = await Controler(new AdresseSaisie(Pays: "DDR", Voie: "Unter den Linden", Commune: "Berlin"));
Exiger(Erreurs(horsListe) == "Commune: « TINQUEUX » n'est pas une commune du code postal 51100 : choisissez-la dans la liste postale."
       && Erreurs(cpCourt) == "CodePostal: Le code postal d'une adresse en France compte cinq chiffres."
       && Erreurs(sansCp) == "CodePostal: « Code postal » est obligatoire."
       && Erreurs(sansVoie) == "Voie: Un numéro de voie sans voie : saisissez la voie."
       && Erreurs(typeHors) == "TypeVoie: « IMP » n'est pas dans la liste « Types de voie » utilisable en saisie."
       && Erreurs(paysHors) == "Pays: « DDR » n'est pas dans la liste « Pays » utilisable en saisie.",
    $"TRA-023 CA03 : une commune hors de la liste postale du code postal, un code postal francais incomplet ou absent, un numero sans voie, un type de voie ou un pays hors saisie sont refuses, champ par champ ({Erreurs(horsListe)})");
var epernay = new AdresseSaisie(Voie: "Avenue de Champagne", TypeVoie: "AV", CodePostal: "51200", Commune: "Epernay");
var horsRessort = await Controler(epernay, ressort: true);
var libre = await Controler(epernay);
Exiger(Erreurs(horsRessort) == "Commune: La commune EPERNAY (51200) n'est pas du ressort du greffe." && libre is { Valide: true, CodeInsee: "51230" },
    $"TRA-023 CA03 : au ressort du greffe seul, une commune d'un autre greffe est refusee ({Erreurs(horsRessort)}) ; sans cette borne, elle est prise");
var etrangere = await Controler(new AdresseSaisie(Pays: "Belgique", Numero: "3", Voie: "Grand-Place", BoitePostale: "12", Complement: "Bâtiment B",
                                                 CodePostal: "1000", Commune: "Bruxelles"));
Exiger(etrangere is { Valide: true, Adresse: { Pays: "BEL", Commune: "BRUXELLES" } }
       && string.Join(" / ", etrangere.Lignes) == "3 Grand-Place / BP 12 Bâtiment B / 1000 BRUXELLES / Belgique",
    $"TRA-023 CA04 : une adresse a l'etranger : commune libre (sans liste postale), pays pris dans sa liste (par son libelle), son nom en derniere ligne ({string.Join(" / ", etrangere.Lignes)} ; {Erreurs(etrangere)})");

var identite = new IdentiteSaisie(Civilite: "M", Nom: "DURAND", Prenoms: "Paul", DateNaissance: "1970-05-12", DepartementNaissance: "51",
                                  CommuneNaissance: "Reims", Nationalite: "Française");
var idBonne = await Controler(null, identite);
var idSansDep = await Controler(null, identite with { DepartementNaissance = null });
var idIncompatible = await Controler(null, identite with { DepartementNaissance = "75" });
var idHomonyme = await Controler(null, identite with { DepartementNaissance = "974", CommuneNaissance = "Saint-Denis" });
var idEtrangerDep = await Controler(null, identite with { PaysNaissance = "BEL", CommuneNaissance = "Bruxelles" });
var idEtranger = await Controler(null, identite with { PaysNaissance = "BEL", DepartementNaissance = null, CommuneNaissance = "Bruxelles", Nationalite = "BELGE" });
Exiger(idBonne.Valide && idHomonyme.Valide && idEtranger.Valide
       && Erreurs(idSansDep) == "DepartementNaissance: La saisie du département est obligatoire quand le pays de naissance est France"
       && Erreurs(idIncompatible) == "DepartementNaissance: Le département 75 n'est pas compatible avec la commune REIMS"
       && Erreurs(idEtrangerDep) == "DepartementNaissance: Le département ne doit pas être renseigné quand le pays de naissance n'est pas France",
    $"TRA-023 CA05 : l'identite d'OPE_IDENTITE : ne en France, departement exige et compatible avec la commune (homonyme departage par le departement) ; ne a l'etranger, departement interdit (messages de RIG v2 : {Erreurs(idIncompatible)})");
var idSansNom = await Controler(null, identite with { Nom = " " });
var idCivilite = await Controler(null, identite with { Civilite = "Mademoiselle (ancienne)" });
var idCiviliteHors = await Controler(null, new IdentiteSaisie(Civilite: "XX", Nom: "DURAND", DepartementNaissance: "51", CommuneNaissance: "Reims"));
var idNationalite = await Controler(null, identite with { Nationalite = "SOVIETIQUE" });
var idInconnue = await Controler(null, identite with { CommuneNaissance = "Atlantis" });
var idDate = await Controler(null, identite with { DateNaissance = "1970-02-30" });
Exiger(Erreurs(idSansNom) == "Nom: « Nom » est obligatoire." && idCivilite.Valide
       && Erreurs(idCiviliteHors) == "Civilite: « XX » n'est pas dans la liste « Civilités » utilisable en saisie."
       && Erreurs(idNationalite) == "Nationalite: « SOVIETIQUE » n'est pas dans la liste « Nationalités » utilisable en saisie."
       && Erreurs(idInconnue) == "CommuneNaissance: La commune de naissance « Atlantis » est introuvable dans la liste des communes."
       && Erreurs(idDate) == "DateNaissance: « Date de naissance » : date invalide.",
    $"TRA-023 CA05 : nom exige ; civilite et nationalite prises dans leurs listes (la civilite rendue saisissable par Amitel au TRA-022 CA04 l'est, par son libelle) ; commune de naissance inconnue et date impossible refusees ({Erreurs(idNationalite)})");

// ============================================================ TRA-024 : creer un code judiciaire en reprenant un code existant

Console.WriteLine("--- TRA-024 : creer un code judiciaire en reprenant un code existant");
var champsCopies = "R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_MODALITE_REGIME, R_PCETAT_MODALITE_PA, R_PCETAT_MODALITE_AJ, R_PCETAT_REGIME_PC_STATS, "
    + "R_PCETAT_CODE_PROC, R_PCETAT_RESOLUTION_PLAN, R_PCETAT_MAJ_PC, R_PCETAT_AUD_FUTURE, R_PCETAT_ASAUVER, R_PCETAT_UTILISABLE_SAISIE";
var copie = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ORJ", "ORJS", "Ouverture redressement judiciaire simplifié"));
var source = await Ligne("PC_ETAT", champsCopies, "R_PCETAT_VALEUR", "ORJ");
Exiger(copie.Code == HttpStatusCode.OK && copie.R is { Fait: true, Valeur: { Code: "ORJS", Libelle: "Ouverture redressement judiciaire simplifié", RegimeStatistiques: "RJ" } }
       && await Ligne("PC_ETAT", champsCopies, "R_PCETAT_VALEUR", "ORJS") == source && source == "1|0|G|S|A|RJ|PROC_RJ|1|1|1|0|1"
       && await Val("SELECT COUNT(*) FROM v2.PC_ETAT_SUIVANT WHERE PETSV_AVANT = 'ORJS'") == "0"
       && await Val("SELECT COUNT(*) FROM v2.PC_ETAT_SAISIE WHERE PETSA_ETAT = 'ORJS'") == "0"
       && await Journal("PC_ETAT|ORJS", "a cree") == 1
       && (await Val("SELECT Apres FROM soc.Journal WHERE IdObjet = 'PC_ETAT|ORJS'")).Contains("\"copie\":\"ORJ\"", StringComparison.Ordinal),
    $"TRA-024 CA01 : un etat de procedure collective neuf reprend tous les champs de l'etat copie sauf sa cle ({source}), sans ses collections (etats suivants, saisie), au journal avec le code copie ({copie.R?.Message})");
var copieSansLibelle = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "CLO", "CLO2"));
Exiger(copieSansLibelle.R is { Fait: true, Valeur: { Libelle: "Clôture pour extinction du passif", RegimeStatistiques: "CLOT" } },
    $"TRA-024 CA01 : sans libelle saisi, la copie prend celui du code copie ({copieSansLibelle.R?.Message})");
var avantRefus = await Val("SELECT COUNT(*) FROM v2.PC_ETAT");
var copieAbsente = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ZZZ", "ZZZ2"));
var copieDeja = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ORJ", "LJ"));
var copieVide = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ORJ", ""));
var copieLongue = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ORJ", new string('O', 21)));
var copieCivilite = await Dupliquer(new CodeADupliquer(ListesReference.Civilites, "M", "MM"), Amitel);
var copieLimite = await Dupliquer(new CodeADupliquer(ListesReference.EtatsPc, "ORJ", "ORJ3"), Limite);
Exiger(copieAbsente.R?.Message == "Code introuvable dans la liste « États de la procédure collective » du greffe (ZZZ)."
       && copieDeja.R?.Message == "Un enregistrement nommé LJ existe déjà. Il n'est pas possible de créer un nouvel enregistrement avec ce nom."
       && copieVide.R?.Message == "« Code » est obligatoire." && copieLongue.R?.Message == "Longueur champ \"Valeur\" trop grande (20 max)."
       && copieCivilite.R?.Message == "RIG v2 ne duplique pas une valeur de « Civilités » : seul un code judiciaire (état de la procédure collective) se copie."
       && copieLimite.Code == HttpStatusCode.Forbidden && await Val("SELECT COUNT(*) FROM v2.PC_ETAT") == avantRefus,
    $"TRA-024 CA02 : code copie introuvable, code neuf deja porte, vide ou trop long, liste qui ne se copie pas, agent sans GTABREF : refuses, rien d'ecrit ({avantRefus} etats)");

// ============================================================ SED-019 : ce que lisent les editions et les statistiques

Console.WriteLine("--- SED-019 : les formes d'edition et les codes des statistiques");
var civilitesEdition = await Liste(new ListeDemandee(ListesReference.Civilites));
await using (var cn = new SqlConnection(b.Connexion))
{
    await cn.OpenAsync();
    var avenue = await ReferencesCommunes.PourEditionAsync(cn, null, ListesReference.TypesVoie, "AV", CancellationToken.None);
    var marne = await ReferencesCommunes.PourEditionAsync(cn, null, ListesReference.Departements, "51", CancellationToken.None);
    var france = await ReferencesCommunes.PourEditionAsync(cn, null, ListesReference.Pays, "FRA", CancellationToken.None);
    var impasse = await ReferencesCommunes.PourEditionAsync(cn, null, ListesReference.TypesVoie, "IMP", CancellationToken.None);
    var absent = await ReferencesCommunes.PourEditionAsync(cn, null, ListesReference.TypesVoie, "ZZ", CancellationToken.None);
    Exiger(civilitesEdition.Valeurs.Single(v => v.Code == "M").Edition == new FormesEdition("M.", "Monsieur", "Monsieur", null)
           && avenue?.Edition == new FormesEdition("AV", "avenue", "avenue", null) && marne?.Edition == new FormesEdition(null, "Marne", null, null)
           && france?.Edition == new FormesEdition(null, "France", "la France", "FRANCE")
           && impasse is { Saisissable: false, Edition.Simplifie: "impasse" } && absent is null,
        $"SED-019 CA01 : une edition lit les formes d'une valeur (abrege, simplifie, developpe, majuscule : les libelles d'edition de ref, repris des colonnes *_EDIT de RIG v2) par ReferencesCommunes.PourEditionAsync, meme hors saisie (Impasse) ; le nom en majuscules d'un departement, que le modele cible ecarte, n'est plus rendu ; un code absent : rien ({avenue?.Edition} ; {marne?.Edition})");
}
var etats = await Liste(new ListeDemandee(ListesReference.EtatsPc, AvecNonSaisissables: true));
var regimeGreffe = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "ORJ", RegimeStatistiques: "SAUV"));
var regimeAmitel = await Tenir(new ValeurATenir(ListesReference.EtatsPc, "ORJ", RegimeStatistiques: "SAUV"), Amitel);
var regimeAilleurs = await Tenir(new ValeurATenir(ListesReference.Civilites, "M", RegimeStatistiques: "X"), Amitel);
Exiger(etats.Valeurs.Single(v => v.Code == "ORJ").RegimeStatistiques == "RJ"
       && regimeGreffe.R?.Message == "« Régime PC (statistiques) » ne se modifie que par l'équipe Amitel : RIG v2 le montre en lecture seule."
       && regimeAmitel.R is { Fait: true, Valeur.RegimeStatistiques: "SAUV" } && await Ligne("PC_ETAT", "R_PCETAT_REGIME_PC_STATS", "R_PCETAT_VALEUR", "ORJ") == "SAUV"
       && regimeAilleurs.R?.Message?.StartsWith("« Régime PC (statistiques) » n'existe que pour un état", StringComparison.Ordinal) == true,
    $"SED-019 CA02 : le regime d'un etat pour les statistiques se lit avec l'etat ; il ne se modifie que par l'equipe Amitel (« {regimeGreffe.R?.Message} ») ; un agent d'Amitel le modifie");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseReferencesCheck : VERT" : $"TransverseReferencesCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;
