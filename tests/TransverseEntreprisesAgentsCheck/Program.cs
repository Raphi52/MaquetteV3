using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;

// Banc du LOT 10 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 19/12/2026) :
// TRA-015 (rapprocher, dissocier ou corriger une entreprise) et TRA-016 (administrer la liste des agents, leurs droits et leurs postes
// de numerisation, en plus des comptes de SOC-004).
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet\socle-transverse.json n'est pas sur ce poste,
// decision du chef du plan) : « a recaler sur le carnet », liste dans docs/reconstruction/transverse-entreprises-agents.md. Un controle
// par critere, qui cite son id ; tout refus a son jumeau accepte.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), deux bases jetables (BaseJetable) supprimees en sortie : la base
// V3 du greffe T001 (toutes les migrations du depot ; c'est aussi la base commune) et sa base V2 (UTILISATEUR, SCANNER, PROFIL_SCANNER,
// aux types de RIG_DEV lus en lecture seule le 19/12/2026). Les tables v2.* de la base V3 sont creees aux memes types.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T001";
const string Agent = @"AMITEL\banc.agent";     // BANC Agent, greffe, role BANC (RCS_RAPP, RCS_DISS, XENTREP, GESTUTIL, GESTSCAN)
const string Amitel = @"AMITEL\banc.amitel";   // AMITEL Alain, Amitel, role BANC
const string Limite = @"AMITEL\banc.limite";   // NODROIT Zoe, greffe, role LIMITE (aucune fonction)
const string Chef = @"AMITEL\banc.chef";       // CHEF Rose, greffe, role GESTION (GESTUTIL seulement)
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

await using var b = await BaseJetable.CreerAsync("TransverseEntreprisesAgentsCheck");
await using var v2 = await BaseJetable.CreerAsync("TransverseEntreprisesAgentsV2");
var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));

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
Task<string> V3(string sql) => Val(b.Connexion, sql);
Task<string> V2(string sql) => Val(v2.Connexion, sql);

// ============================================================ 0. LES BASES

await Sql(b.Connexion, """
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'EXPL', N'Exploitation'), ('T001', 'GREF', N'Greffe');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseEntreprisesAgents'), ('LIMITE', 'Banc : admis sans fonction'),
                                               ('GESTION', 'Banc : gestion des utilisateurs seule');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, v.Desactive, v.Amitel, v.Admin
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT', 'EXPL', 0, 0, 0), (102, 'banc.amitel', 'AMITEL', 'Alain', 'AAMI', 'EXPL', 0, 1, 0),
                 (103, 'banc.admin', 'ADMIN', 'Anne', 'AADM', 'EXPL', 0, 1, 1), (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD', 'GREF', 0, 0, 0),
                 (105, 'banc.parti', 'DEPART', 'Denis', 'DDEP', 'GREF', 1, 0, 0), (106, 'banc.chef', 'CHEF', 'Rose', 'RCHE', 'GREF', 0, 0, 0),
                 (107, 'paul.martin', 'MARTIN', 'Agent', 'PMAR', 'GREF', 0, 0, 0))
         AS v (IdV2, Compte, Nom, Prenom, Abrege, Service, Desactive, Amitel, Admin)
    JOIN soc.Service s ON s.Abrege = v.Service;
    INSERT INTO soc.CompteRole (IdCompte, Role)
    SELECT Id, CASE WHEN CompteWindows = 'banc.limite' THEN 'LIMITE' WHEN CompteWindows = 'banc.chef' THEN 'GESTION' ELSE 'BANC' END FROM soc.Compte;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, ReserveAmitel)
    SELECT v.Code, v.Libelle, v.TypeV2, v.Amitel
    FROM (VALUES ('RCS_RAPP', 'Rapprocher un dossier RCS a une entreprise', 'PROCVB6', 0), ('RCS_DISS', 'Dissociation d''entreprise', 'PROCVB6', 0),
                 ('XENTREP', 'Correction d''une entreprise', 'PROCVB6', 0), ('GESTUTIL', 'Gestion des utilisateurs', 'DLL', 0),
                 ('GESTSCAN', 'Gestion des scanners', 'DLL', 1)) AS v (Code, Libelle, TypeV2, Amitel)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
    INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', Code FROM soc.Fonction WHERE Code IN ('RCS_RAPP', 'RCS_DISS', 'XENTREP', 'GESTUTIL', 'GESTSCAN');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('GESTION', 'GESTUTIL');
    """);

// Les entreprises et leurs dossiers (rec.DossierRcs), numeros fixes pour la lecture du banc. Depuis RCS-004 (lot 39), une entreprise est une
// PERSONNE (rcs.Personne) et ses noms dates (rcs.Identite, numeros de ENTREPRISE), comme l'import les pose : chaque personne a ici une identite
// courante de meme numero ; le SIREN valide est celui de la personne. ZETA (7) a une adresse et un complement de denomination, que la nouvelle
// entreprise d'une dissociation reprend.
await Sql(b.Connexion, """
    INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('M.')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
    INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('SAS'), ('SARL'), ('SA')) AS v (c)
        WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite) VALUES (70, '7 rue du Banc', '38000', 'GRENOBLE');
    SET IDENTITY_INSERT rcs.Adresse OFF;
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature, Siren) VALUES (1, 'Morale', '732829320'), (2, 'Morale', NULL), (3, 'Morale', '552100554'),
        (4, 'Physique', NULL), (5, 'Physique', NULL), (6, 'Physique', NULL), (7, 'Morale', '443061841'), (8, 'Morale', NULL), (9, 'Morale', NULL),
        (10, 'Morale', NULL);
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique, CodeNaf, IdAdresse, ComplementDenomination) VALUES
        (1, 1, '732829320', 'PM', 'ALPHA BANC SAS', NULL, NULL, 'SAS', '6201Z', NULL, NULL),
        (2, 2, NULL,        'PM', 'ALPHA BANC', NULL, NULL, NULL, NULL, NULL, NULL),
        (3, 3, '552100554', 'PM', 'BETA BANC', NULL, NULL, NULL, NULL, NULL, NULL),
        (4, 4, NULL,        'M.', 'GAMMA Jean', 'GAMMA', 'Jean', NULL, NULL, NULL, NULL),
        (5, 5, NULL,        'M.', 'DELTA Paul', 'DELTA', 'Paul', NULL, NULL, NULL, NULL),
        (6, 6, NULL,        'M.', 'DELTA Paul', 'DELTA', 'Paul', NULL, NULL, NULL, NULL),
        (7, 7, '443061841', 'PM', 'ZETA BANC', NULL, NULL, 'SARL', '4711D', 70, 'ZETA COMPLEMENT'),
        (8, 8, NULL,        'PM', 'ETA BANC', NULL, NULL, NULL, NULL, NULL, NULL),
        (9, 9, NULL,        'PM', 'THETA BANC', NULL, NULL, NULL, NULL, NULL, NULL),
        (10, 10, NULL,      'PM', 'IOTA BANC', NULL, NULL, NULL, NULL, NULL, NULL);
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rec.DossierRcs ON;
    INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, ProvisoirementSans,
        CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur,
        Eirl, AutoEntrepreneurRegularise)
    SELECT v.Id, v.Ent, v.TypeRcs, v.Num, '20000101', 'C', 0, 0, '20200101', v.Etat, 'A', 0, 0, 0, 0, 0, 0, 0
    FROM (VALUES (1, 1, 'B1', '2000B00001', '1'), (2, 2, 'B1', '2001B00002', '5'), (3, 3, 'B1', '2002B00003', '1'),
                 (4, 4, 'A1', '2003A00004', '5'), (5, 5, 'AC', '2004A00005', '1'), (6, 6, 'A1', '2005A00006', '1'),
                 (7, 7, 'B1', '2006B00007', '1'), (8, 7, 'B2', '2006B00008', '1'), (9, 8, 'B1', '2007B00009', '1'),
                 (10, 9, 'B1', '2008B00010', '1'), (11, 10, 'B1', '2009B00011', '5'), (12, 2, 'B2', '2001B00012', '5'))
         AS v (Id, Ent, TypeRcs, Num, Etat);
    SET IDENTITY_INSERT rec.DossierRcs OFF;
    SET IDENTITY_INSERT rec.Inscription ON;
    INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, Renouvelable, EtatInfo, DateDiffusion, EtatVax)
    SELECT v.Id, CONCAT('I', v.Id), 'NANT', 0, '20200101', 0, 'A', '20200101', '0000' FROM (VALUES (61), (62), (63), (64)) AS v (Id);
    SET IDENTITY_INSERT rec.Inscription OFF;

    -- Ce qui cite les entreprises, reste dans sa copie telle quelle (v2.*), aux types de RIG_DEV.
    CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_DSRCS int NULL, PRCLL_ID_RPRTR int NOT NULL);
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_ID_DSRCS int NULL, PREVE_ID_RPRTR int NULL);
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_RPRTR int NULL, PRT_ID_DSRCS int NULL);
    CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL);
    CREATE TABLE v2.NON_INSCRIT (NINSC_ID_NINSC int NOT NULL PRIMARY KEY, NINSC_ID_RPRTR int NULL);
    CREATE TABLE v2.AVOIR_INSCRIPTION (X_AVINS_ID_INSCR int NOT NULL, X_AVINS_ID_RPRTR int NOT NULL);
    CREATE TABLE v2.EDI_IS_DEBITEUR (ISDEB_ID_ISDEB int NOT NULL PRIMARY KEY, ISDEB_ID_RPRTR int NULL);
    CREATE TABLE v2.EDI_IM_DEBITEUR (IMDEB_ID_IMDEB int NOT NULL PRIMARY KEY, IMDEB_ID_RPRTR int NULL);
    -- ALPHA BANC (2) : rapprochee de ALPHA BANC SAS (1). La PC 22 et la prevention 32 la citent sans citer de dossier ; la PC 26 cite
    -- un de ses dossiers mais une autre entreprise. ZETA (7) : dissociee de son dossier 8. THETA (9) : corrigee.
    INSERT INTO v2.PROCEDURE_COLLECTIVE VALUES (21, 2, 2), (22, NULL, 2), (23, 8, 7), (24, 7, 7), (25, 8, 1), (26, 12, 3);
    INSERT INTO v2.PREVENTION VALUES (31, 2, 2), (32, NULL, 2), (33, 1, 1);
    INSERT INTO v2.PARTIE VALUES (41, 2, NULL), (42, 1, NULL), (43, 7, NULL);
    INSERT INTO v2.DEBITEUR_END VALUES (51, 2, 61), (52, 7, 62), (53, 9, 63), (54, 9, 64);
    INSERT INTO v2.NON_INSCRIT VALUES (91, 10);
    INSERT INTO v2.AVOIR_INSCRIPTION VALUES (61, 2), (62, 1), (64, 9);
    INSERT INTO v2.EDI_IS_DEBITEUR VALUES (71, 2), (72, 1);
    INSERT INTO v2.EDI_IM_DEBITEUR VALUES (81, 2);

    -- Les scanners du greffe (copie V3) et les demandes (derniere demande d'un agent).
    CREATE TABLE v2.SCANNER (SCANR_ID_SCANR int NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL, SCANR_ENABLED bit NOT NULL);
    INSERT INTO v2.SCANNER VALUES (1, 'Accueil', 'DR-S150 ACCUEIL', 1), (2, 'Greffe', 'FI-7160 GREFFE', 1), (3, NULL, 'TWAIN INCONNU', 0),
                                  (4, 'Archives', 'DR-C240 ARCHIVES', 1);
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_UTLST int NULL, DMND_DATE_CREATION datetime NULL);
    INSERT INTO v2.DEMANDE VALUES (1, 101, '20261201 09:00'), (2, 101, '20261215 10:30'), (3, 106, '20261110 08:00');
    """);

// La base V2 du greffe : les fiches des agents, les scanners et les profils de numerisation (types de RIG_DEV).
await Sql(v2.Connexion, """
    CREATE TABLE dbo.UTILISATEUR (UTLST_ID_UTLST int NOT NULL PRIMARY KEY, UTLST_LOGIN varchar(35) NOT NULL, UTLST_INITIALES varchar(50) NULL,
        UTLST_IMPRIMANTE_DEFAUT varchar(255) NULL, UTLST_IMPRIMANTE_DEFAUT_LOT1 varchar(50) NULL, UTLST_BAC_SORTIE varchar(256) NULL,
        UTLST_SCANNER_DEFAUT varchar(100) NULL, UTLST_ID_SCANNER_DEFAUT int NULL, UTLST_PROFIL_SCANNER_DEFAUT varchar(1000) NULL);
    INSERT INTO dbo.UTILISATEUR (UTLST_ID_UTLST, UTLST_LOGIN, UTLST_INITIALES, UTLST_SCANNER_DEFAUT, UTLST_ID_SCANNER_DEFAUT) VALUES
        (101, 'banc.agent', 'BA', NULL, NULL), (102, 'banc.amitel', 'AA', NULL, NULL), (104, 'banc.limite', NULL, 'FI-7160 GREFFE', 2),
        (106, 'banc.chef', 'RC', NULL, NULL);
    CREATE TABLE dbo.SCANNER (SCANR_ID_SCANR int NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL, SCANR_ENABLED bit NOT NULL);
    INSERT INTO dbo.SCANNER VALUES (1, 'Accueil', 'DR-S150 ACCUEIL', 1), (2, 'Greffe', 'FI-7160 GREFFE', 1), (3, NULL, 'TWAIN INCONNU', 0),
                                   (4, 'Archives', 'DR-C240 ARCHIVES', 1);
    CREATE TABLE dbo.PROFIL_SCANNER (PSCAN_ID_PSCAN int NOT NULL PRIMARY KEY, PSCAN_NOM_PROFIL varchar(50) NOT NULL, PSCAN_ID_UTLST int NOT NULL,
        PSCAN_PARTAGE bit NOT NULL);
    INSERT INTO dbo.PROFIL_SCANNER VALUES (1, 'Couleur 300', 101, 0), (2, 'Noir partage', 104, 1), (3, 'Prive de Zoe', 104, 0);
    """);

// Le greffe T001 au catalogue : sa base V3 et sa base V2 sont les deux bases jetables, sur le SQL Server des bancs.
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql(b.Connexion, "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
          "VALUES (@c, N'Greffe du banc', @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
          ("@c", Greffe), ("@s", instance), ("@v2", v2.Nom), ("@v3", b.Nom));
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

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Poster<T>(string adresse, object corps, string? compte = Agent) where T : class
{
    var req = new HttpRequestMessage(HttpMethod.Post, adresse) { Content = JsonContent.Create(corps) };
    if (compte is not null) req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
string E(string route, string greffe = Greffe) => RoutesEntreprises.Pour(route, greffe);
string A(string route, string greffe = Greffe) => RoutesAgents.Pour(route, greffe);
Task<(HttpStatusCode Code, FicheEntreprise? Corps, string Brut)> Fiche(int id, string compte = Agent)
    => Poster<FicheEntreprise>(E(RoutesEntreprises.Fiche), new EntrepriseVisee(id), compte);
Task<(HttpStatusCode Code, ResultatEntreprise? Corps, string Brut)> Rapprocher(int dossier, int? destination, string compte = Agent)
    => Poster<ResultatEntreprise>(E(RoutesEntreprises.Rapprocher), new DemandeRapprochement(dossier, destination, "Banc"), compte);
Task<string> Journal() => V3("SELECT COUNT(*) FROM soc.Journal WHERE Famille IN ('entreprise', 'compte', 'scanner')");
Task<string> EntrepriseDu(int dossier) => V3($"SELECT ISNULL(CONVERT(varchar(10), IdEntreprise), 'NULL') FROM rec.DossierRcs WHERE Id = {dossier}");

// ============================================================ TRA-015 — les entreprises

// --- TRA-015 CA01 : retrouver une entreprise, ses dossiers et ce qui la cite.
{
    var (code, trouvees, brut) = await Poster<EntrepriseTrouvee[]>(E(RoutesEntreprises.Rechercher), new RechercheEntreprisesDuGreffe("alpha banc"));
    Exiger(code == HttpStatusCode.OK && trouvees?.Select(t => t.Id).OrderBy(i => i).SequenceEqual([1, 2]) == true,
           $"TRA-015 CA01 : « alpha banc » trouve ALPHA BANC SAS et ALPHA BANC, chaque mot dans la denomination ({code} {brut[..Math.Min(brut.Length, 160)]})");
    var (_, parSiren, _) = await Poster<EntrepriseTrouvee[]>(E(RoutesEntreprises.Rechercher), new RechercheEntreprisesDuGreffe("552100554"));
    var (_, parNumero, _) = await Poster<EntrepriseTrouvee[]>(E(RoutesEntreprises.Rechercher), new RechercheEntreprisesDuGreffe("2006B00008"));
    var (_, vide, _) = await Poster<EntrepriseTrouvee[]>(E(RoutesEntreprises.Rechercher), new RechercheEntreprisesDuGreffe("  "));
    Exiger(parSiren?.SingleOrDefault()?.Id == 3 && parNumero?.SingleOrDefault()?.Id == 7
           && parNumero[0].Dossiers.Select(d => d.NumeroGestion).SequenceEqual(["2006B00007", "2006B00008"]) && vide?.Length == 0,
           "TRA-015 CA01 : par SIREN (BETA), par numero de gestion d'un dossier (ZETA, ses deux dossiers) ; une recherche vide ne liste pas le registre");
    var (cf, alpha, _) = await Fiche(2);
    Exiger(cf == HttpStatusCode.OK && alpha is { Denomination: "ALPHA BANC", Dissociable: true } && alpha.Dossiers.Length == 2
           && alpha.Citations == new CitationsEntreprise(2, 2, 1, 1, 0) && alpha.Dossiers.All(d => d.Radie && !d.PersonnePhysique),
           $"TRA-015 CA01 : la fiche d'ALPHA BANC dit ses 2 dossiers radies, 2 PC, 2 preventions, 1 partie, 1 debiteur d'inscription ({alpha?.Citations})");
    var (cAbsente, _, _) = await Fiche(999);
    var (cInconnu, _, _) = await Poster<FicheEntreprise>(E(RoutesEntreprises.Fiche), new EntrepriseVisee(2), @"AMITEL\personne");
    var (cLimite, _, _) = await Fiche(2, Limite);
    Exiger(cAbsente == HttpStatusCode.NotFound && cInconnu is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized && cLimite == HttpStatusCode.OK,
           $"TRA-015 CA01 : entreprise absente 404, agent inconnu refuse ({cInconnu}) ; la lecture ne demande aucune fonction (agent sans fonction : {cLimite})");
}

// --- TRA-015 CA02 : les refus du rapprochement (ULT_RAPP_VERIF.cls), chacun avec son jumeau accepte.
{
    var journal = await Journal();
    var (c1, r1, _) = await Rapprocher(2, null);
    var (c2, r2, _) = await Rapprocher(7, 8);
    var (c3, r3, _) = await Rapprocher(3, 1);
    var (c4, r4, _) = await Rapprocher(4, 1);
    var (c5, r5, _) = await Rapprocher(2, 6);
    var (c6, r6, _) = await Rapprocher(11, 1);
    Exiger(c1 == HttpStatusCode.UnprocessableEntity && r1?.Message == "Une nouvelle entreprise doit être sélectionnée.",
           $"TRA-015 CA02 : sans destination, refus de RIG v2 « Une nouvelle entreprise doit être sélectionnée. » ({c1} {r1?.Message})");
    Exiger(c2 == HttpStatusCode.UnprocessableEntity && r2?.Message == "RAPPROCHEMENT IMPOSSIBLE : Les deux entreprises sont identiques.",
           $"TRA-015 CA02 : deux dossiers de la meme entreprise : « Les deux entreprises sont identiques. » ({r2?.Message})");
    Exiger(c3 == HttpStatusCode.UnprocessableEntity && r3?.Message?.Contains("doit obligatoirement être radié (sauf agents commerciaux et Eirl)") == true,
           $"TRA-015 CA02 : un dossier B1 non radie ne se rapproche pas ({r3?.Message})");
    Exiger(c4 == HttpStatusCode.UnprocessableEntity && r4?.Message?.StartsWith("RAPPROCHEMENT IMPOSSIBLE : une Personne Physique ne peut pas être rapprochée d'une Personne Morale") == true
           && c5 == HttpStatusCode.UnprocessableEntity && r5?.Message?.StartsWith("RAPPROCHEMENT IMPOSSIBLE : une Personne Morale ne peut pas être rapprochée d'une Personne Physique") == true,
           $"TRA-015 CA02 : une personne physique (A1) ne va pas sur une personne morale, ni l'inverse ({r4?.Message} | {r5?.Message})");
    Exiger(c6 == HttpStatusCode.UnprocessableEntity && r6?.Message?.Contains("non-inscrit") == true,
           $"TRA-015 CA02 : une entreprise qui a un non-inscrit n'est pas rapprochee par la V3 (cas NI de RCS_RAPP non repris), motif dit ({r6?.Message})");
    Exiger(await Journal() == journal && await V3("SELECT CONCAT((SELECT COUNT(*) FROM rcs.Personne), '/', COUNT(*), '/', SUM(CAST(EstCourante AS int))) FROM rcs.Identite") == "10/10/10"
           && await EntrepriseDu(3) == "3" && await EntrepriseDu(4) == "4",
           "TRA-015 CA02 : chaque refus n'ecrit rien (entreprises, dossiers et journal inchanges)");
    // Jumeau : un agent commercial (AC) non radie se rapproche, sans controle de radiation ni de genre (ULT_RAPP_VERIF.cls).
    var (cj, rj, brutj) = await Rapprocher(5, 6);
    Exiger(cj == HttpStatusCode.OK && rj is { Fait: true } && rj.Entreprise?.Id == 6 && await EntrepriseDu(5) == "6"
           && await V3("SELECT COUNT(*) FROM rcs.Personne WHERE Id = 5") == "0"
           && await V3("SELECT CONCAT(IdPersonne, '|', EstCourante) FROM rcs.Identite WHERE Id = 5") == "6|0",
           $"TRA-015 CA02 : jumeau accepte -- l'agent commercial DELTA (AC, non radie) rejoint l'autre DELTA ({cj} {brutj[..Math.Min(brutj.Length, 160)]})");
}

// --- TRA-015 CA03 : le rapprochement reporte tout sur l'entreprise gardee et supprime la rapprochee (ULT_1RAPPROCHE.cls) -- CONTROLE CLE.
{
    var journal = int.Parse(await Journal(), CultureInfo.InvariantCulture);
    var (code, r, brut) = await Rapprocher(2, 1);
    Exiger(code == HttpStatusCode.OK && r is { Fait: true } && r.Entreprise?.Id == 1,
           $"TRA-015 CA03 : ALPHA BANC (dossier radie 2001B00002) rapprochee d'ALPHA BANC SAS ({code} {brut[..Math.Min(brut.Length, 200)]})");
    // Relu apres « rechargement » : une nouvelle lecture, par une autre requete. ALPHA BANC n'existe plus comme entreprise (sa personne est
    // supprimee) ; son nom reste, nom passe d'ALPHA BANC SAS (RCS-004 : un nom ne s'efface plus) -- sa fiche est celle de la gardee.
    var (_, relue, _) = await Fiche(1);
    var (cAncienne, ancienne, _) = await Fiche(2);
    Exiger(relue is not null && relue.Dossiers.Select(d => d.NumeroGestion).SequenceEqual(["2000B00001", "2001B00002", "2001B00012"])
           && cAncienne == HttpStatusCode.OK && ancienne is { Id: 1, Denomination: "ALPHA BANC SAS" }
           && await V3("SELECT COUNT(*) FROM rcs.Personne WHERE Id = 2") == "0"
           && await V3("SELECT CONCAT(IdPersonne, '|', EstCourante, '|', Denomination) FROM rcs.Identite WHERE Id = 2") == "1|0|ALPHA BANC"
           && await V3("SELECT CONCAT(p.Siren, '|', i.Id) FROM rcs.Personne AS p JOIN rcs.Identite AS i ON i.IdPersonne = p.Id AND i.EstCourante = 1 WHERE p.Id = 1") == "732829320|1",
           $"TRA-015 CA03 : relue, ALPHA BANC SAS a les TROIS dossiers ; ALPHA BANC n'est plus une entreprise, son nom est un nom passe d'ALPHA BANC SAS ({string.Join(",", relue?.Dossiers.Select(d => d.NumeroGestion) ?? [])} ; fiche 2 : {cAncienne} {ancienne?.Id})");
    Exiger(await V3("SELECT STRING_AGG(CONCAT(PRCLL_ID_PRCLL, ':', PRCLL_ID_RPRTR), ',') WITHIN GROUP (ORDER BY PRCLL_ID_PRCLL) FROM v2.PROCEDURE_COLLECTIVE") == "21:1,22:1,23:7,24:7,25:1,26:1"
           && await V3("SELECT STRING_AGG(CONCAT(PREVE_ID_PREVE, ':', PREVE_ID_RPRTR), ',') WITHIN GROUP (ORDER BY PREVE_ID_PREVE) FROM v2.PREVENTION") == "31:1,32:1,33:1",
           "TRA-015 CA03 : ses procedures collectives et preventions (par son dossier ou par elle) passent sur ALPHA BANC SAS ; les autres ne bougent pas");
    Exiger(await V3("SELECT CONCAT((SELECT PRT_ID_RPRTR FROM v2.PARTIE WHERE PRT_ID_PRT = 41), '/', (SELECT PRT_ID_RPRTR FROM v2.PARTIE WHERE PRT_ID_PRT = 43), '/', " +
                    "(SELECT DBEND_ID_RPRTR FROM v2.DEBITEUR_END WHERE DBEND_ID_DBEND = 51), '/', (SELECT ISDEB_ID_RPRTR FROM v2.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISDEB = 71), '/', " +
                    "(SELECT IMDEB_ID_RPRTR FROM v2.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMDEB = 81))") == "1/7/1/1/1",
           "TRA-015 CA03 : sa partie, son debiteur d'inscription et ses debiteurs EDI passent sur ALPHA BANC SAS ; la partie de ZETA ne bouge pas");
    Exiger(await V3("SELECT STRING_AGG(CONCAT(X_AVINS_ID_INSCR, ':', X_AVINS_ID_RPRTR), ',') FROM v2.AVOIR_INSCRIPTION") == "64:9",
           "TRA-015 CA03 : AVOIR_INSCRIPTION est vide pour les deux entreprises (Avoir_Inscription de RIG v2), celle de THETA reste");
    var ligne = await V3("SELECT TOP (1) CONCAT(Verbe, ' | ', Objet, ' | ', IdObjet, ' | ', Agent, ' | ', Ecran, ' | ', Avant) FROM soc.Journal WHERE Famille = 'entreprise' ORDER BY Id DESC");
    Exiger(int.Parse(await Journal(), CultureInfo.InvariantCulture) == journal + 1 && ligne.StartsWith("a supprime | l'entreprise ALPHA BANC (2001B00002, 2001B00012) rapprochée de ALPHA BANC SAS")
           && ligne.Contains("| 2 | Agent BANC | Banc |") && ligne.Contains("\"Denomination\":\"ALPHA BANC\"") && ligne.Contains("\"parties\":[41]")
           && ligne.Contains("\"procedures\":[21,22,26]"),
           $"TRA-015 CA03 : une ligne au journal des gestes, au nom de l'agent, avec la fiche supprimee et chaque ligne reportee ({ligne[..Math.Min(ligne.Length, 260)]})");
}

// --- TRA-015 CA04 : dissocier un dossier de son entreprise (RCS_DISS) ; refus de ULT_DISS_VERIF.cls et son jumeau.
{
    var journal = await Journal();
    var (c1, r1, _) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Dissocier), new DemandeDissociation(9, null, "Banc"));
    Exiger(c1 == HttpStatusCode.UnprocessableEntity && r1?.Message == "DISSOCIATION IMPOSSIBLE : L'entreprise sélectionnée doit avoir au minimum deux dossiers, deux non inscrits ou un dossier et un non inscrit."
           && await Journal() == journal && await V3("SELECT CONCAT((SELECT COUNT(*) FROM rcs.Personne), '/', COUNT(*)) FROM rcs.Identite") == "8/10",
           $"TRA-015 CA04 : ETA n'a qu'un dossier : refus de RIG v2, rien d'ecrit ({r1?.Message})");
    var (code, r, brut) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Dissocier), new DemandeDissociation(8, null, "Banc"));
    var nouvelle = r?.Entreprise?.Id ?? -1;
    Exiger(code == HttpStatusCode.OK && r is { Fait: true } && nouvelle > 10 && await EntrepriseDu(8) == nouvelle.ToString(CultureInfo.InvariantCulture)
           && await EntrepriseDu(7) == "7",
           $"TRA-015 CA04 : le dossier 2006B00008 quitte ZETA BANC pour une NOUVELLE entreprise ({code} {brut[..Math.Min(brut.Length, 200)]})");
    var (_, relue, _) = await Fiche(nouvelle);
    var (_, zeta, _) = await Fiche(7);
    Exiger(relue is { Denomination: "ZETA BANC", Siren: "443061841", FormeJuridique: "SARL", CodeNaf: "4711D", Dissociable: false }
           && relue.Dossiers.Select(d => d.NumeroGestion).SequenceEqual(["2006B00008"])
           && zeta is { Dissociable: false } && zeta.Dossiers.Select(d => d.NumeroGestion).SequenceEqual(["2006B00007"])
           && await V3($"SELECT CONCAT(n.IdAdresse, '|', n.ComplementDenomination, '|', n.EstCourante, '|', p.Nature, '|', COALESCE(p.Siren, 'sans SIREN'), '|', " +
                       $"CASE WHEN n.IdPersonne = 7 THEN 'ZETA' ELSE 'autre personne' END) FROM rcs.Identite AS n JOIN rcs.Personne AS p ON p.Id = n.IdPersonne WHERE n.Id = {nouvelle}")
              == "70|ZETA COMPLEMENT|1|Morale|sans SIREN|autre personne"
           && await V3("SELECT CONCAT(Denomination, '|', EstCourante, '|', IdAdresse) FROM rcs.Identite WHERE Id = 7") == "ZETA BANC|1|70",
           "TRA-015 CA04 : relues, la nouvelle entreprise -- une autre personne -- reprend l'identite et l'adresse de l'ancienne avec son seul dossier ; " +
           "le SIREN de ZETA reste a ZETA (ecrit sur la nouvelle, a regarder) ; ZETA garde l'autre dossier, son nom inchange");
    Exiger(await V3("SELECT STRING_AGG(CONCAT(PRCLL_ID_PRCLL, ':', PRCLL_ID_RPRTR), ',') WITHIN GROUP (ORDER BY PRCLL_ID_PRCLL) FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN (23, 24, 25)")
           == $"23:{nouvelle},24:7,25:1",
           "TRA-015 CA04 : la PC du dossier qui citait ZETA suit le dossier ; celle de l'autre dossier, et celle qui cite une autre entreprise, restent (ULT_9DISS.cls)");
    Exiger(r!.Avertissements.SequenceEqual(["Attention : les inscriptions de privilèges ne seront pas reportées sur la nouvelle entreprise.",
                                            "Attention : les parties ne seront pas reportées sur la nouvelle entreprise."])
           && await V3("SELECT PRT_ID_RPRTR FROM v2.PARTIE WHERE PRT_ID_PRT = 43") == "7"
           && await V3("SELECT DBEND_ID_RPRTR FROM v2.DEBITEUR_END WHERE DBEND_ID_DBEND = 52") == "7",
           $"TRA-015 CA04 : les parties et les privileges restent sur ZETA, signales comme dans RIG v2 ({string.Join(" | ", r.Avertissements)})");
    Exiger(await V3("SELECT TOP (1) CONCAT(Verbe, '|', IdObjet) FROM soc.Journal WHERE Famille = 'entreprise' ORDER BY Id DESC") == $"a cree|{nouvelle}",
           "TRA-015 CA04 : la dissociation va au journal des gestes (la nouvelle entreprise creee)");
    // Rapprocher puis dissocier, aller-retour : la nouvelle entreprise (dossier 8, actif) ne se rapproche pas ; une fois dissocie, le
    // dossier radie 2001B00012 d'ALPHA BANC SAS repart sous une identite saisie.
    var identite = new IdentiteEntreprise("PM", "ALPHA BANC HOLDING", null, null, null, "ABH", "380129866", "SA", null);
    var (cd, rd, _) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Dissocier), new DemandeDissociation(12, identite, "Banc"));
    var (_, holding, _) = await Fiche(rd?.Entreprise?.Id ?? -1);
    Exiger(cd == HttpStatusCode.OK && holding is { Denomination: "ALPHA BANC HOLDING", Sigle: "ABH", Siren: "380129866", FormeJuridique: "SA", CodeNaf: null }
           && holding.Dossiers.Select(d => d.NumeroGestion).SequenceEqual(["2001B00012"])
           && await V3("SELECT PRCLL_ID_RPRTR FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = 26") == holding.Id.ToString(CultureInfo.InvariantCulture)
           && await V3($"SELECT p.Siren FROM rcs.Identite AS i JOIN rcs.Personne AS p ON p.Id = i.IdPersonne WHERE i.Id = {holding.Id}") == "380129866",
           $"TRA-015 CA04 : apres le rapprochement, un des dossiers repart (dissocie) sous l'identite saisie, avec sa PC ({holding?.Denomination})");
    var (cMauvaise, rMauvaise, _) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Dissocier),
        new DemandeDissociation(1, identite with { Siren = "123456789" }, "Banc"));
    Exiger(cMauvaise == HttpStatusCode.UnprocessableEntity && rMauvaise?.Message == "Le numéro de Siren est non valide" && await EntrepriseDu(1) == "1",
           $"TRA-015 CA04 : une identite saisie invalide (SIREN) refuse la dissociation, rien d'ecrit ({rMauvaise?.Message})");
}

// --- TRA-015 CA05 : corriger une entreprise (XENTREP) ; les refus et leur jumeau ; l'etat VAX de son inscription (ULT_XENTREP.cls).
{
    IdentiteEntreprise Theta(string? denomination = "THETA BANC SA", string? siren = "812345676", string? civilite = "PM", string? sigle = "TB")
        => new(civilite, denomination, null, null, null, sigle, siren, "SA", "6420Z");
    Task<(HttpStatusCode Code, ResultatEntreprise? Corps, string Brut)> Corriger(IdentiteEntreprise i, string compte = Agent)
        => Poster<ResultatEntreprise>(E(RoutesEntreprises.Corriger), new CorrectionEntreprise(9, i, "Banc"), compte);
    var journal = await Journal();
    var refus = new (IdentiteEntreprise Identite, string Message)[]
    {
        (Theta(denomination: " "), "La dénomination est obligatoire."),
        (Theta(civilite: null), "La civilité est obligatoire."),
        (Theta(siren: "81234567"), "N° de Siren incorrect : la longueur n'est pas égale à 9."),
        (Theta(siren: "8123456AB"), "N° de Siren incorrect : il ne doit contenir que des caractères numériques"),
        (Theta(siren: "812345677"), "Le numéro de Siren est non valide"),
        (Theta(sigle: new string('S', 129)), "Le sigle dépasse 128 caractères (129 saisis) : rien n'est enregistré."),
        // Les listes du greffe (FK_Identite_Civilite, FK_Identite_FormeJuridique de RCS-004) : refus dit, pas une erreur technique.
        (Theta(civilite: "ZZ"), "La civilité « ZZ » n'est pas dans la liste des civilités : rien n'est enregistré."),
        (Theta() with { FormeJuridique = "XYZ" }, "La forme juridique « XYZ » n'est pas dans la liste des formes juridiques : rien n'est enregistré."),
    };
    var tous = true;
    foreach (var (identite, message) in refus)
    {
        var (c, r, _) = await Corriger(identite);
        tous &= c == HttpStatusCode.UnprocessableEntity && r?.Message == message;
        if (r?.Message != message) Console.WriteLine($"      attendu « {message} », lu « {r?.Message} » ({c})");
    }
    Exiger(tous && await Journal() == journal && await V3("SELECT STRING_AGG(CONCAT(Denomination, '|', EstCourante), ',') FROM rcs.Identite WHERE IdPersonne = 9") == "THETA BANC|1",
           "TRA-015 CA05 : civilite et denomination obligatoires, SIREN de RIG v2 (longueur, chiffres, cle), longueur des colonnes, civilite et forme " +
           "juridique des listes du greffe : refuses, rien d'ecrit");
    var (code, ok, brut) = await Corriger(Theta(siren: "812 345 676", sigle: new string('S', 128)));
    var (_, relue, _) = await Fiche(9);
    Exiger(code == HttpStatusCode.OK && ok is { Fait: true } && relue is { Denomination: "THETA BANC SA", Siren: "812345676", FormeJuridique: "SA", CodeNaf: "6420Z" }
           && relue.Sigle?.Length == 128 && ok.Entreprise?.Id == relue.Id
           && await V3("SELECT CONCAT(Denomination, '|', EstCourante) FROM rcs.Identite WHERE Id = 9") == "THETA BANC|0"
           && await V3("SELECT CONCAT(i.Denomination, '|', i.EstCourante, '|', p.Siren) FROM rec.DossierRcs AS d JOIN rcs.Identite AS i ON i.Id = d.IdEntreprise " +
                       "JOIN rcs.Personne AS p ON p.Id = i.IdPersonne WHERE d.Id = 10") == "THETA BANC SA|1|812345676",
           $"TRA-015 CA05 : jumeau accepte (SIREN espace, sigle de 128 caracteres) ; relue, l'entreprise est corrigee : un nom de plus, courant, que son dossier vise, son SIREN attribue ; l'ancien nom reste ({code} {brut[..Math.Min(brut.Length, 160)]})");
    Exiger(await V3("SELECT STRING_AGG(CONCAT(Id, ':', EtatVax), ',') WITHIN GROUP (ORDER BY Id) FROM rec.Inscription WHERE Id IN (63, 64)") == "63:0101,64:0000",
           "TRA-015 CA05 : l'inscription de son PREMIER debiteur repasse a l'etat VAX 0101 (a retransmettre), l'autre non");
    var ligne = await V3("SELECT TOP (1) CONCAT(Verbe, '|', Objet, '|', Avant, '|', Apres) FROM soc.Journal WHERE Famille = 'entreprise' ORDER BY Id DESC");
    Exiger(ligne.StartsWith("a modifie|l'entreprise THETA BANC (2008B00010)|") && ligne.Contains("\"denomination\":\"THETA BANC\"")
           && ligne.Contains("\"denomination\":\"THETA BANC SA\"") && ligne.Contains("\"inscriptionARetransmettre\":63"),
           $"TRA-015 CA05 : la correction va au journal avec l'identite avant et apres ({ligne[..Math.Min(ligne.Length, 200)]})");
    var avant = await Journal();
    var (cMeme, rMeme, _) = await Corriger(Theta(sigle: new string('S', 128)));
    Exiger(cMeme == HttpStatusCode.OK && rMeme is { Fait: true } && await Journal() == avant
           && await V3("SELECT COUNT(*) FROM rcs.Identite WHERE IdPersonne = 9") == "2",
           "TRA-015 CA05 : la meme identite renvoyee ne change rien : rien n'est ecrit ni journalise");
}

// --- TRA-015 CA06 : chaque geste exige la fonction de RIG v2 de son processus ; greffe hors catalogue ; sans session.
{
    var journal = await Journal();
    var (cr, rr, _) = await Rapprocher(4, 6, Limite);
    var (cd, _, _) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Dissocier), new DemandeDissociation(1, null, "Banc"), Limite);
    var (cc, _, _) = await Poster<ResultatEntreprise>(E(RoutesEntreprises.Corriger), new CorrectionEntreprise(9, new("PM", "X", null, null, null, null, null, null, null), null), Limite);
    Exiger(cr == HttpStatusCode.Forbidden && rr?.Message == "Vous n'êtes pas autorisé à exécuter le processus 'RCS_RAPP'."
           && cd == HttpStatusCode.Forbidden && cc == HttpStatusCode.Forbidden && await Journal() == journal && await EntrepriseDu(4) == "4",
           $"TRA-015 CA06 : sans RCS_RAPP, RCS_DISS, XENTREP : 403 avec le message de RIG v2, rien d'ecrit ({rr?.Message})");
    // Jumeau : avec RCS_RAPP, le meme rapprochement (personne physique radiee A1 -> A1) passe.
    var (cj, rj, _) = await Rapprocher(4, 6);
    Exiger(cj == HttpStatusCode.OK && rj?.Entreprise?.Id == 6 && await EntrepriseDu(4) == "6",
           "TRA-015 CA06 : jumeau -- avec la fonction, la personne physique radiee GAMMA rejoint DELTA (A1 vers A1)");
    var (cg, _, _) = await Poster<FicheEntreprise>(E(RoutesEntreprises.Fiche, "Z999"), new EntrepriseVisee(1));
    var (cs, _, _) = await Poster<FicheEntreprise>(E(RoutesEntreprises.Fiche), new EntrepriseVisee(1), compte: null);
    Exiger(cg == HttpStatusCode.NotFound && cs is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
           $"TRA-015 CA06 : greffe hors catalogue 404, sans session refuse ({cg}, {cs})");
}

// ============================================================ TRA-016 — les agents, leurs postes, les scanners

// --- TRA-016 CA01 : la liste des agents, filtree comme RIG v2 (OPE_RECHERCHE_UTILISATEUR.cs).
{
    async Task<string[]> Liste(RechercheAgents q, string compte = Agent)
        => (await Poster<AgentTrouve[]>(A(RoutesAgents.Rechercher), q, compte)).Corps?.Select(a => a.Compte.CompteWindows).ToArray() ?? ["(rien)"];
    var greffe = await Liste(new(null, "Tous", null));
    var amitel = await Liste(new(null, "Tous", null), Amitel);
    Exiger(!greffe.Contains("banc.admin") && greffe.Contains("banc.amitel") && greffe.Length == 6 && amitel.Contains("banc.admin") && amitel.Length == 7,
           $"TRA-016 CA01 : un agent du greffe ne voit pas le compte administrateur, un agent d'Amitel le voit ({string.Join(",", greffe)})");
    Exiger((await Liste(new(null, "Inactif", null))).SequenceEqual(["banc.parti"]) && !(await Liste(new(null, "Actif", null))).Contains("banc.parti"),
           "TRA-016 CA01 : filtre Actif / Inactif / Tous");
    var origineAmitel = await Liste(new(null, "Tous", "Amitel"), Amitel);
    var origineGreffe = await Liste(new(null, "Tous", "Greffe"), Amitel);
    var origineIgnoree = await Liste(new(null, "Tous", "Amitel"));
    Exiger(origineAmitel.OrderBy(x => x).SequenceEqual(["banc.admin", "banc.amitel"]) && !origineGreffe.Contains("banc.amitel") && origineGreffe.Length == 5
           && origineIgnoree.Length == 6,
           "TRA-016 CA01 : filtre Amitel / Greffe pour un agent d'Amitel ; ignore pour un agent du greffe (RIG v2 le masque)");
    var parPrenom = await Liste(new("agent", "Tous", null));
    var parNom = await Liste(new("nodroit", "Tous", null));
    var deuxMots = await Liste(new("banc rose", "Tous", null));
    Exiger(parPrenom.OrderBy(x => x).SequenceEqual(["banc.agent", "paul.martin"]) && parNom.Length == 0 && deuxMots.SequenceEqual(["banc.chef"]),
           $"TRA-016 CA01 : la recherche porte sur le compte et le prenom (pas le nom), chaque mot doit s'y trouver ({string.Join(",", parPrenom)})");
    var (_, avecDates, _) = await Poster<AgentTrouve[]>(A(RoutesAgents.Rechercher), new RechercheAgents(null, "Tous", null, DerniereDemande: true));
    var (_, sansDates, _) = await Poster<AgentTrouve[]>(A(RoutesAgents.Rechercher), new RechercheAgents(null, "Tous", null));
    Exiger(avecDates?.Single(a => a.Compte.CompteWindows == "banc.agent").DerniereDemande == new DateTime(2026, 12, 15, 10, 30, 0)
           && avecDates.Single(a => a.Compte.CompteWindows == "banc.chef").DerniereDemande == new DateTime(2026, 11, 10, 8, 0, 0)
           && avecDates.Single(a => a.Compte.CompteWindows == "banc.limite").DerniereDemande is null && sansDates?.All(a => a.DerniereDemande is null) == true,
           "TRA-016 CA01 : la colonne « Derniere demande », sur demande : la date de creation de la derniere demande de l'agent");
}

// --- TRA-016 CA02 : les postes d'un agent (OPE_EDITION_UTILISATEUR.cs) : lus et ecrits dans sa fiche RIG v2.
{
    var idLimite = int.Parse(await V3("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.limite'"), CultureInfo.InvariantCulture);
    var (cl, lus, brutl) = await Poster<PostesAgent>(A(RoutesAgents.Postes), new DemandeSurCompte(idLimite, null));
    Exiger(cl == HttpStatusCode.OK && lus is { Disponible: true, ScannerDefaut: "FI-7160 GREFFE" }
           && lus.Scanners.SequenceEqual(["DR-C240 ARCHIVES", "DR-S150 ACCUEIL", "FI-7160 GREFFE"])
           && lus.Profils.SequenceEqual(["Noir partage", "Prive de Zoe"]),
           $"TRA-016 CA02 : les postes de Zoe lus dans RIG v2 ; les scanners ACTIFS du greffe ; ses profils et les partages ({cl} {brutl[..Math.Min(brutl.Length, 200)]})");
    var journal = int.Parse(await Journal(), CultureInfo.InvariantCulture);
    var demande = new DemandePostes(idLimite, "ZN", "DR-C240 ARCHIVES", "Noir partage", "RCS-ETAGE1", @"\\srv\JUD-ETAGE2", "Bac 2", "Banc");
    var (cm, rm, brutm) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), demande);
    Exiger(cm == HttpStatusCode.OK && rm is { Fait: true, Postes: { Initiales: "ZN", ScannerDefaut: "DR-C240 ARCHIVES", ProfilScanner: "Noir partage",
                                                                   ImprimanteRcs: "RCS-ETAGE1", ImprimanteJudiciaire: @"\\srv\JUD-ETAGE2", BacSortie: "Bac 2" } },
           $"TRA-016 CA02 : ses postes donnes, la reponse les relit ({cm} {brutm[..Math.Min(brutm.Length, 200)]})");
    Exiger(await V2("SELECT CONCAT(UTLST_INITIALES, '|', UTLST_SCANNER_DEFAUT, '|', UTLST_ID_SCANNER_DEFAUT, '|', UTLST_PROFIL_SCANNER_DEFAUT, '|', " +
                    "UTLST_IMPRIMANTE_DEFAUT_LOT1, '|', UTLST_IMPRIMANTE_DEFAUT, '|', UTLST_BAC_SORTIE) FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = 'banc.limite'")
           == @"ZN|DR-C240 ARCHIVES|4|Noir partage|RCS-ETAGE1|\\srv\JUD-ETAGE2|Bac 2",
           "TRA-016 CA02 : relus dans la fiche RIG v2 : le numero du scanner (UTLST_ID_SCANNER_DEFAUT) est resolu par son nom, comme RIG v2");
    var ligne = await V3("SELECT TOP (1) CONCAT(Verbe, '|', Objet, '|', Avant, '|', Apres) FROM soc.Journal WHERE Famille = 'compte' ORDER BY Id DESC");
    Exiger(int.Parse(await Journal(), CultureInfo.InvariantCulture) == journal + 1 && ligne.StartsWith("a modifie|les postes du compte banc.limite|")
           && ligne.Contains("\"scannerDefaut\":\"FI-7160 GREFFE\"") && ligne.Contains("\"scannerDefaut\":\"DR-C240 ARCHIVES\""),
           "TRA-016 CA02 : le geste va au journal des gestes, avant et apres");
    var refus = new (DemandePostes Demande, string Message)[]
    {
        (demande with { ScannerDefaut = "TWAIN INCONNU" }, "Le scanner « TWAIN INCONNU » n'est pas un scanner actif du greffe : il ne peut pas être donné par défaut."),
        (demande with { ProfilScanner = "Couleur 300" }, "Le profil « Couleur 300 » n'est ni un profil de cet agent ni un profil partagé."),
        (demande with { ImprimanteRcs = new string('I', 51) }, "L'imprimante du RCS dépasse 50 caractères (51 saisis) : rien n'est enregistré."),
    };
    var tous = true;
    foreach (var (d, message) in refus)
    {
        var (c, r, _) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), d);
        tous &= c == HttpStatusCode.OK && r is { Fait: false } && r.Message == message;
        if (r?.Message != message) Console.WriteLine($"      attendu « {message} », lu « {r?.Message} »");
    }
    Exiger(tous && await V2("SELECT UTLST_SCANNER_DEFAUT FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = 'banc.limite'") == "DR-C240 ARCHIVES",
           "TRA-016 CA02 : scanner inactif, profil d'un autre agent, imprimante trop longue : refuses, la fiche ne bouge pas");
    var (cv, rv, _) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), new DemandePostes(idLimite, "ZN", "", null, null, null, null, "Banc"));
    Exiger(cv == HttpStatusCode.OK && rv is { Fait: true } && await V2("SELECT CONCAT(ISNULL(UTLST_SCANNER_DEFAUT, 'NULL'), '|', ISNULL(CONVERT(varchar, UTLST_ID_SCANNER_DEFAUT), 'NULL'), '|', ISNULL(UTLST_BAC_SORTIE, 'NULL')) FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = 'banc.limite'") == "NULL|NULL|NULL",
           "TRA-016 CA02 : jumeau -- une valeur vide efface (scanner et son numero, bac de sortie)");
}

// --- TRA-016 CA03 : qui administre les postes : GESTUTIL, et jamais une fiche Amitel pour un agent du greffe.
{
    var idAmitel = int.Parse(await V3("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.amitel'"), CultureInfo.InvariantCulture);
    var idParti = int.Parse(await V3("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.parti'"), CultureInfo.InvariantCulture);
    var idChef = int.Parse(await V3("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.chef'"), CultureInfo.InvariantCulture);
    var (cLimite, _, brutLimite) = await Poster<PostesAgent>(A(RoutesAgents.Postes), new DemandeSurCompte(idChef, null), Limite);
    var (cListe, _, _) = await Poster<AgentTrouve[]>(A(RoutesAgents.Rechercher), new RechercheAgents(null, null, null), Limite);
    Exiger(cLimite == HttpStatusCode.Forbidden && brutLimite.Contains("GESTUTIL") && cListe == HttpStatusCode.Forbidden,
           $"TRA-016 CA03 : sans GESTUTIL, ni la liste ni les postes : 403 ({brutLimite})");
    var (cChef, rChef, _) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), new DemandePostes(idAmitel, "XX", null, null, null, null, null, null), Chef);
    var (cLire, _, _) = await Poster<PostesAgent>(A(RoutesAgents.Postes), new DemandeSurCompte(idAmitel, null), Chef);
    Exiger(cChef == HttpStatusCode.OK && rChef is { Fait: false, Message: "Ce compte n'existe pas, ou il est géré par Amitel." } && cLire == HttpStatusCode.NotFound
           && await V2("SELECT UTLST_INITIALES FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = 'banc.amitel'") == "AA",
           "TRA-016 CA03 : un agent du greffe (GESTUTIL seule) ne lit ni ne touche les postes d'un agent d'Amitel");
    var (cAmi, rAmi, _) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), new DemandePostes(idAmitel, "AL", null, null, null, null, null, null), Amitel);
    Exiger(cAmi == HttpStatusCode.OK && rAmi is { Fait: true } && await V2("SELECT UTLST_INITIALES FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = 'banc.amitel'") == "AL",
           "TRA-016 CA03 : jumeau -- un agent d'Amitel les modifie");
    var (cSans, rSans, _) = await Poster<ResultatPostes>(A(RoutesAgents.ModifierPostes), new DemandePostes(idParti, "DD", null, null, null, null, null, null), Chef);
    Exiger(cSans == HttpStatusCode.OK && rSans is { Fait: false } && rSans.Message == "Le compte banc.parti n'a pas de fiche dans RIG v2 pour ce greffe : ses postes ne s'y enregistrent pas.",
           $"TRA-016 CA03 : un compte sans fiche RIG v2 : le motif est dit, rien d'ecrit ({rSans?.Message})");
}

// --- TRA-016 CA04 : les scanners du greffe (OPE_SCANNER.cs) : liste filtree, renommer, desactiver -- reserve a Amitel avec GESTSCAN.
{
    async Task<ScannerDuGreffe[]> Scanners(RechercheScanners q) => (await Poster<ScannerDuGreffe[]>(A(RoutesAgents.Scanners), q, Amitel)).Corps ?? [];
    var tous = await Scanners(new(null, "Tous"));
    Exiger(tous.Select(s => s.Libelle).SequenceEqual(["Accueil", "Archives", "Greffe", "TWAIN INCONNU"])
           && tous.Single(s => s.Nom == "FI-7160 GREFFE").Utilisateurs == 0 && tous.Single(s => s.Nom == "TWAIN INCONNU") is { Actif: false },
           $"TRA-016 CA04 : les 4 scanners, par libelle (le nom quand il est vide), avec leurs utilisateurs ({string.Join(",", tous.Select(s => $"{s.Libelle}:{s.Utilisateurs}"))})");
    Exiger((await Scanners(new(null, "Inactif"))).Select(s => s.Nom).SequenceEqual(["TWAIN INCONNU"]) && (await Scanners(new(null, "Actif"))).Length == 3
           && (await Scanners(new("dr accueil", "Tous"))).Select(s => s.Nom).SequenceEqual(["DR-S150 ACCUEIL"]),
           "TRA-016 CA04 : filtres Actif / Inactif et plein texte sur le libelle et le nom");
    var (cAgent, _, brutAgent) = await Poster<ScannerDuGreffe[]>(A(RoutesAgents.Scanners), new RechercheScanners(null, null), Agent);
    var (cChef, _, _) = await Poster<ResultatScanner>(A(RoutesAgents.ModifierScanner), new DemandeScanner("FI-7160 GREFFE", "X", false, null), Chef);
    Exiger(cAgent == HttpStatusCode.Forbidden && brutAgent.Contains("Seul un agent d'Amitel") && cChef == HttpStatusCode.Forbidden
           && await V3("SELECT SCANR_LIBELLE FROM v2.SCANNER WHERE SCANR_ID_SCANR = 2") == "Greffe",
           $"TRA-016 CA04 : un agent du greffe, meme avec GESTSCAN, ne gere pas les scanners : 403 ({brutAgent})");
    var journal = await Journal();
    var (cVide, rVide, _) = await Poster<ResultatScanner>(A(RoutesAgents.ModifierScanner), new DemandeScanner("FI-7160 GREFFE", "  ", false, "Banc"), Amitel);
    var (cInconnu, rInconnu, _) = await Poster<ResultatScanner>(A(RoutesAgents.ModifierScanner), new DemandeScanner("ABSENT", "X", true, "Banc"), Amitel);
    Exiger(cVide == HttpStatusCode.OK && rVide?.Message == "Le libellé du scanner est obligatoire : rien n'est enregistré."
           && rInconnu?.Message == "Le scanner « ABSENT » n'est pas dans les scanners du greffe : rien n'est fait." && await Journal() == journal,
           "TRA-016 CA04 : libelle vide ou scanner inconnu : refus, rien d'ecrit");
    var (cm, rm, brutm) = await Poster<ResultatScanner>(A(RoutesAgents.ModifierScanner), new DemandeScanner("FI-7160 GREFFE", "Greffe 2e etage", false, "Banc"), Amitel);
    Exiger(cm == HttpStatusCode.OK && rm is { Fait: true, Scanner: { Libelle: "Greffe 2e etage", Actif: false } }
           && await V3("SELECT CONCAT(SCANR_LIBELLE, '|', SCANR_ENABLED) FROM v2.SCANNER WHERE SCANR_ID_SCANR = 2") == "Greffe 2e etage|0"
           && int.Parse(await Journal(), CultureInfo.InvariantCulture) == int.Parse(journal, CultureInfo.InvariantCulture) + 1,
           $"TRA-016 CA04 : renomme et desactive dans la base V3, avec sa ligne au journal ({cm} {brutm[..Math.Min(brutm.Length, 160)]})");
    // La base V3 fait foi (lot 6 du plan-72560f4a) : le geste n'ecrit pas la base RIG v2, la recopie y porte le changement (regle de
    // SCANNER, Serveur/Recopie/ReglesParametresGreffe.cs ; prouve par tests/SansV2Check, point 4).
    Exiger(await V2("SELECT CONCAT(SCANR_LIBELLE, '|', SCANR_ENABLED) FROM dbo.SCANNER WHERE SCANR_ID_SCANR = 2") == "Greffe|1",
           "TRA-016 CA04 : le geste n'ecrit pas la base RIG v2 (la recopie l'y porte)");
    var idLimite = int.Parse(await V3("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.limite'"), CultureInfo.InvariantCulture);
    var (_, postes, _) = await Poster<PostesAgent>(A(RoutesAgents.Postes), new DemandeSurCompte(idLimite, null));
    Exiger(postes is not null && !postes.Scanners.Contains("FI-7160 GREFFE"),
           "TRA-016 CA04 : desactive, le scanner n'est plus propose par defaut aux agents");
}

// --- TRA-016 CA05 : supprimer un scanner (_Supprimer) : refuse quand un agent l'a par defaut ; sinon supprime de la base V3.
{
    await Sql(v2.Connexion, "UPDATE dbo.UTILISATEUR SET UTLST_SCANNER_DEFAUT = 'DR-S150 ACCUEIL' WHERE UTLST_LOGIN = 'banc.chef';");
    var (c1, r1, _) = await Poster<ResultatScanner>(A(RoutesAgents.SupprimerScanner), new ScannerVise("DR-S150 ACCUEIL", "Banc"), Amitel);
    Exiger(c1 == HttpStatusCode.OK && r1 is { Fait: false, Message: "Le scanner à supprimer est utilisé comme scanner par défaut." } && r1.Scanner?.Utilisateurs == 1
           && await V3("SELECT COUNT(*) FROM v2.SCANNER WHERE SCANR_ID_SCANR = 1") == "1",
           $"TRA-016 CA05 : le scanner de Rose ne se supprime pas, message de RIG v2 ({r1?.Message})");
    var journal = int.Parse(await Journal(), CultureInfo.InvariantCulture);
    var (c2, r2, _) = await Poster<ResultatScanner>(A(RoutesAgents.SupprimerScanner), new ScannerVise("TWAIN INCONNU", "Banc"), Amitel);
    Exiger(c2 == HttpStatusCode.OK && r2 is { Fait: true, Scanner: null }
           && await V3("SELECT COUNT(*) FROM v2.SCANNER WHERE SCANR_NOM = 'TWAIN INCONNU'") == "0" && await V2("SELECT COUNT(*) FROM dbo.SCANNER WHERE SCANR_NOM = 'TWAIN INCONNU'") == "1"
           && await V3("SELECT TOP (1) CONCAT(Verbe, '|', Objet) FROM soc.Journal WHERE Famille = 'scanner' ORDER BY Id DESC") == "a supprime|le scanner TWAIN INCONNU"
           && int.Parse(await Journal(), CultureInfo.InvariantCulture) == journal + 1,
           "TRA-016 CA05 : jumeau -- un scanner que personne n'a par defaut est supprime de la base V3 (la recopie le retire de RIG v2), et journalise");
    var (c3, _, _) = await Poster<ResultatScanner>(A(RoutesAgents.SupprimerScanner), new ScannerVise("DR-C240 ARCHIVES", "Banc"), Limite);
    Exiger(c3 == HttpStatusCode.Forbidden && await V3("SELECT COUNT(*) FROM v2.SCANNER WHERE SCANR_ID_SCANR = 4") == "1",
           "TRA-016 CA05 : sans GESTSCAN, 403, rien n'est supprime");
}

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseEntreprisesAgentsCheck : VERT" : $"TransverseEntreprisesAgentsCheck : ROUGE, {echecs.Count} echec(s)");
return echecs.Count == 0 ? 0 : 1;
