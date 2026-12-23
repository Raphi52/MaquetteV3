using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

// Banc du LOT 2 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 18/12/2026) :
// TRA-001 (retrouver une demande et corriger ses informations), TRA-002 (historique de traitement d'une demande, activite d'un agent),
// TRA-021 (interrompre une demande et la reprendre la ou on l'a laissee), et le point d'entree des lots 6 et 7 (DemandesDuGreffe).
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet\socle-transverse.json n'est pas sur ce poste,
// decision du chef du plan) : « a recaler sur le carnet », liste dans docs/reconstruction/transverse-demandes.md. Un controle par
// critere, qui cite son id ; tout refus a son jumeau accepte.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie. Toutes les
// migrations du depot y sont jouees (TRA-021_interruptions.sql comprise) ; c'est a la fois la base commune (catalogue, comptes) et la base
// V3 du greffe T001 du catalogue. Les tables v2.* lues et ecrites sont creees aux types de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV,
// lu en lecture seule le 18/12/2026).

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T001";
const string Agent = @"AMITEL\banc.agent";      // BANC Agent, IdV2 101, service EXPL, role BANC (toutes les fonctions)
const string Second = @"AMITEL\banc.second";    // MARTIN Paul, IdV2 102, service GREF, role BANC
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe, IdV2 104, service EXPL, role LIMITE (aucune fonction)
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

await using var b = await BaseJetable.CreerAsync("TransverseDemandesCheck");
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

// ============================================================ 0. LA BASE : comptes, fonctions, tables V2, demandes

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'EXPL', N'Exploitation'), ('T001', 'GREF', N'Greffe');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseDemandes'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, 0
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT', 'EXPL'), (102, 'banc.second', 'MARTIN', 'Paul', 'PMAR', 'GREF'),
                 (103, 'banc.double', 'MARTIN', 'Paul', 'PMA2', 'GREF'), (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD', 'EXPL'))
         AS v (IdV2, Compte, Nom, Prenom, Abrege, Service)
    JOIN soc.Service s ON s.Abrege = v.Service;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows IN ('banc.agent', 'banc.second') THEN 'BANC' ELSE 'LIMITE' END FROM soc.Compte;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
    SELECT v.Code, v.Libelle, v.TypeV2
    FROM (VALUES ('MDEMANDE', 'Modifier une demande', 'PROCVB6'), ('XDEMANDE', 'Modification d''une demande', 'PROCVB6'), ('RAP_DEM', 'Visualiser le rapport general d''une demande', 'PROCVB6'),
                 ('CTRLACT', 'Controle d''activite d''un greffe', 'PROCVB6'), ('IMMAT', 'Immatriculation', 'EXE'),
                 ('DCA', 'Depot des comptes annuels', 'DLL'), ('MODIF', 'Modification', 'EXE'), ('REQUI', 'Requisitions', 'DLL'))
         AS v (Code, Libelle, TypeV2)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction f WHERE f.Code = v.Code);
    -- BANC a tout, sauf REQUI (le processus d'une demande que l'agent n'a pas le droit de traiter, TRA-021 CA06).
    INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', Code FROM soc.Fonction WHERE Code IN ('MDEMANDE', 'XDEMANDE', 'RAP_DEM', 'CTRLACT', 'IMMAT', 'DCA', 'MODIF');

    CREATE TABLE v2.ETAT_DEMANDE (R_ETATDEMAND_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ETATDEMAND_LIBELLE_ECRAN varchar(35) NOT NULL);
    INSERT INTO v2.ETAT_DEMANDE VALUES ('A', N'Arrivée'), ('I', N'Interrompue'), ('N', N'Réclamation'), ('O', N'Refusée'), ('Q', N'Qualifiée'),
        ('R', N'Réservée'), ('T', N'Terminée'), ('V', N'Validée'), ('W', N'En attente'), ('X', N'Supprimée');
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMND_ID_CTGR int NULL, DMND_ID_UTLST int NULL, DMND_ID_ARRV int NULL,
        DMND_ID_DSRCS int NULL, DMND_ID_DMND_INHIBITRICE int NULL, DMND_ID_AFFRE int NULL, DMND_ID_DMND_MERE int NULL,
        DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL, DMND_NUM_INDICATIF varchar(14) NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL,
        DMND_EN_COURS bit NOT NULL DEFAULT (0), DMND_CODE_PROSS varchar(40) NULL, DMND_LIBELLE varchar(70) NULL, DMND_LIBELLE_ECRAN varchar(35) NULL,
        DMND_NUM_LIAISON varchar(14) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_LES_NUMEROS varchar(128) NULL, DMND_INHIBEE bit NOT NULL DEFAULT (0),
        DMND_DATE_VALIDATION datetime NULL, DMND_DATE_CREATION datetime NULL DEFAULT (getdate()), DMND_DATE_MODIFICATION datetime NULL,
        DMND_INTERROMPU varchar(max) NULL, DMND_ID_ACTRC int NULL, DMND_ID_AUTRE int NULL, DMND_FOCUS bit NOT NULL DEFAULT (0),
        DMND_ARRIVEE_SAISIE bit NOT NULL DEFAULT (0), DMND_EDITION bit NOT NULL DEFAULT (0), DMND_TEXTE_INHIBITEUR varchar(255) NULL, DMND_ID_ADRBS int NULL);
    CREATE TABLE v2.TYPE_EVENEMENT (R_TYPEEVENEM_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEEVENEM_LIBELLE_ECRAN varchar(35) NULL, R_TYPEEVENEM_UTILISABLE_SAISIE bit NULL);
    INSERT INTO v2.TYPE_EVENEMENT VALUES ('RINFO', N'Demande d''informations', 1), ('VDA', N'Validation d''une demande', 1), ('VIEUX', N'Ancien', 0);
    CREATE TABLE v2.CODE_MOTIF (R_CODEMOTIF_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEMOTIF_LIBELLE_ECRAN varchar(35) NULL, R_CODEMOTIF_DEVELOPPE_EDIT varchar(max) NULL,
        R_CODEMOTIF_UTILISABLE_SAISIE bit NULL);
    INSERT INTO v2.CODE_MOTIF VALUES ('9LIB', N'Motif libre', 'Veuillez', 1), ('TJOUIS', N'Titre de jouissance', 'Copie du justificatif', 1);
    CREATE TABLE v2.EVENEMENT_ATTENDU (EVNAT_ID_DMND int NULL, EVNAT_TYPE_EVENEMENT varchar(10) NOT NULL, EVNAT_DEMANDE_ATTENDUE varchar(10) NULL, EVNAT_DOSSIER_ATTENDU varchar(10) NULL,
        EVNAT_ETAT bit NOT NULL, EVNAT_DATE_TRANSMIS datetime NULL, EVNAT_ID_EVNAT int IDENTITY(1, 1) NOT NULL PRIMARY KEY);
    CREATE TABLE v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVATDT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, EVATDT_ID_EVNAT int NULL, EVATDT_DATE_TRAITEMENT datetime NULL,
        EVATDT_ETAT_DEMANDE varchar(1) NULL, EVATDT_DATE_RECEPTION datetime NULL);
    CREATE TABLE v2.MOTIF_EVENEMENT (MTFEV_ID_EVNAT int NULL, MTFEV_CODE_MOTIF varchar(10) NOT NULL, MTFEV_NUM_ORDRE smallint NOT NULL, MTFEV_TEXTE_MOTIF varchar(max) NULL,
        MTFEV_ETAT_SURVENU bit NOT NULL, MTFEV_ID_MTFEV int IDENTITY(1, 1) NOT NULL PRIMARY KEY);
    CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int IDENTITY(1, 1) NOT NULL PRIMARY KEY, PSSGC_CFE varchar(5) NOT NULL, PSSGC_NUM_LIAISON varchar(20) NOT NULL,
        PSSGC_DATE_CFE datetime NULL, PSSGC_ETAT_CFE varchar(5) NOT NULL, PSSGC_DIRECT bit NOT NULL, PSSGC_RM bit NULL, PSSGC_CCI bit NULL, PSSGC_CA bit NULL,
        PSSGC_EMISSION_EDI bit NULL, PSSGC_IS_DEMAT bit NOT NULL);
    CREATE TABLE v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMTLCF_ORIGINE varchar(20) NOT NULL, DMTLCF_CODE_EMETTEUR varchar(8) NULL,
        DMTLCF_ID_DMND int NULL, DMTLCF_ID_DMND_PJ int NULL, DMTLCF_XML varchar(max) NULL, DMTLCF_XMLT varchar(max) NULL, DMTLCF_XML_PAIEMENT varchar(max) NULL,
        DMTLCF_XML_COMPLEMENT varchar(max) NULL);
    CREATE TABLE v2.DEMAT_MAJFO (MAJFO_ID_MAJFO int IDENTITY(1, 1) NOT NULL PRIMARY KEY, MAJFO_ID_DMTLCF int NULL, MAJFO_XML_FONCTIONNEL varchar(max) NULL, MAJFO_XML_TECHNIQUE varchar(max) NULL);
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
        LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE int NOT NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
        LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NOT NULL, LRPGN_SERVEUR_APPLI varchar(255) NULL);
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(1, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL, AFFRE_ID_UTLST_EN_COURS int NULL);
    CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NOT NULL,
        ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NOT NULL DEFAULT (0),
        ARRV_CASE_COURRIER varchar(10) NULL);
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NULL, FACTU_ID_CLIEN int NULL,
        FACTU_DATE_CREATION datetime NULL);
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY);
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_ENCMT int NULL, VENTI_ID_AFFRE int NULL);
    CREATE TABLE v2.DEMAT_DCA (DMTDCA_ID_DMTDCA int NOT NULL PRIMARY KEY, DMTDCA_ID_DMND int NULL);
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
    VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), N'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
    """);

// Les affaires 1 a 20 (la 7 et la 8 verrouillees par MARTIN Paul, 102).
await Sql("INSERT INTO v2.AFFAIRE (AFFRE_DATE_CREATION) SELECT TOP (20) '20260101' FROM sys.all_objects; " +
          "UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = 102 WHERE AFFRE_ID_AFFRE IN (7, 8);");
async Task Demande(string numero, string nom, string etat, bool enCours, string code, string? dossier, int? agent, int affaire,
                   bool inhibee = false, DateTime? validee = null)
    => await Sql("""
        INSERT INTO v2.DEMANDE (DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_NUM_INDICATIF, DMND_ID_UTLST,
                                DMND_ID_AFFRE, DMND_INHIBEE, DMND_DATE_CREATION, DMND_DATE_VALIDATION, DMND_DATE_MODIFICATION)
        VALUES (@n, @nom, @e, @ec, @c, @d, @u, @a, @inh, '20260301', @v, '20260301')
        """, ("@n", numero), ("@nom", nom), ("@e", etat), ("@ec", enCours), ("@c", code), ("@d", dossier), ("@u", agent), ("@a", affaire),
        ("@inh", inhibee), ("@v", validee));
await Demande("D2600000001", "Immatriculation - ALPHA BANC", "Q", false, "IMMAT", "2019B00001", 101, 1);
await Demande("D2600000002", "Arrivee - BETA BANC", "A", false, "IMMAT", null, null, 2);
await Demande("D2600000003", "Depot des comptes - GAMMA BANC", "V", false, "DCA", "2018B00003", 101, 3, validee: new DateTime(2026, 3, 2));
await Demande("D2600000004", "Depot dematerialise - DELTA BANC", "I", false, "DCA", null, 101, 4);
await Demande("D2600000005", "Modification - EPSILON BANC", "I", false, "MODIF", null, 101, 5);
await Demande("D2600000006", "Reservee - ZETA BANC", "R", false, "IMMAT", null, 101, 6);
await Demande("D2600000007", "En cours ailleurs - ETA BANC", "Q", true, "IMMAT", null, 102, 7);
await Demande("D2600000008", "Affaire verrouillee - THETA BANC", "Q", false, "IMMAT", null, null, 8);
await Demande("D2600000009", "Inhibee - IOTA BANC", "W", false, "IMMAT", null, null, 9, inhibee: true);
await Demande("D2600000010", "Reprise - KAPPA BANC", "Q", false, "IMMAT", "2020B00010", null, 10);
await Demande("D2600000011", "Concurrence - LAMBDA BANC", "Q", false, "IMMAT", null, null, 11);
await Demande("D2600000012", "Encaissement seul - MU BANC", "Q", false, "IMMAT", null, null, 12);
await Demande("D2600000013", "Encaissement partage - NU BANC", "Q", false, "IMMAT", null, null, 13);
await Demande("D2600000014", "Encaissement partage - XI BANC", "Q", false, "MODIF", null, null, 14);
await Demande("D2600000015", "Requisition - OMICRON BANC", "Q", false, "REQUI", null, null, 15);
await Demande("D2600000016", "Arrivee - PI BANC", "A", false, "IMMAT", null, null, 16);
string Id(string numero) => $"(SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = '{numero}')";
await Sql($"""
    -- D2600000004 : une formalite dematerialisee (DEMAT_DCA) ; D2600000012 : un encaissement a elle seule ; 13 et 14 : un encaissement partage.
    INSERT INTO v2.DEMAT_DCA VALUES (1, {Id("D2600000004")});
    INSERT INTO v2.ENCAISSEMENT VALUES (1), (2);
    INSERT INTO v2.VENTILATION VALUES (1, 1, 12), (2, 2, 13), (3, 2, 14);
    -- D2600000007 : en cours chez MARTIN Paul, sa session ouverte ; D2600000009 : une saisie gardee (mais la demande est inhibee).
    INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE, LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI)
    VALUES ({Id("D2600000007")}, 102, '20260310', 1, '20260310 08:00', '', 'PCMARTIN/paul.martin');
    INSERT INTO tra.Interruption (IdDemande, NumeroDemande, Etape, Saisie, Agent, InterrompueLe)
    VALUES ({Id("D2600000009")}, 'D2600000009', 3, CONCAT(NCHAR(123), N'"ancienne":"saisie"', NCHAR(125)), 'banc.second', '20260305 10:00');
    -- L'activite (TRA-002) : la semaine du 02/03/2026, une session hors periode (09/03), et 601 sessions le 10/02/2026.
    INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE, LRPGN_HEURE_FIN,
                                    LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI) VALUES
        ({Id("D2600000003")}, 101, '20260302', 1, '20260302 09:00', '20260302 09:10', 'V', 'PCBANC/banc.agent'),
        ({Id("D2600000005")}, 102, '20260303', 1, '20260303 10:00', '20260303 10:20', 'I', 'PCMARTIN/paul.martin'),
        ({Id("D2600000005")}, 103, '20260304', 2, '20260304 11:00', '20260304 11:05', 'I', 'PCMARTIN2/paul.martin'),
        ({Id("D2600000006")}, 104, '20260305', 1, '20260305 14:00', '20260305 14:30', 'R', 'PCZOE/zoe.nodroit'),
        ({Id("D2600000004")}, 102, '20260309', 1, '20260309 09:00', '20260309 09:30', 'I', 'PCMARTIN/paul.martin');
    INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE, LRPGN_HEURE_FIN,
                                    LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI)
    SELECT TOP (600) {Id("D2600000014")}, 101, '20260210', ROW_NUMBER() OVER (ORDER BY (SELECT 1)), '20260210 08:00', '20260210 08:01', 'Q', 'PCBANC/banc.agent'
    FROM sys.all_objects a CROSS JOIN sys.all_objects c;
    INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE, LRPGN_HEURE_FIN,
                                    LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI)
    VALUES ({Id("D2600000013")}, 101, '20260210', 1, '20260210 09:00', '20260210 09:01', 'Q', 'PCBANC/banc.agent');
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

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Poster<T>(string route, object corps, string compte = Agent) where T : class
{
    var req = new HttpRequestMessage(HttpMethod.Post, RoutesSocleDemandes.Pour(route, Greffe)) { Content = JsonContent.Create(corps) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
async Task<FicheDemande> Fiche(string numero, string compte = Agent)
{
    var (code, fiche, brut) = await Poster<FicheDemande>(RoutesSocleDemandes.Fiche, new DemandeVisee(numero), compte);
    return code == HttpStatusCode.OK && fiche is not null ? fiche : throw new InvalidOperationException($"fiche {numero} : {(int)code} {brut}");
}
async Task<(HttpStatusCode Code, ResultatDemande? R, string Brut)> Corriger(CorrectionDemande c, string compte = Agent)
    => await Poster<ResultatDemande>(RoutesSocleDemandes.Corriger, c, compte);
async Task<(HttpStatusCode Code, RepriseDemande? R, string Brut)> Reprendre(string numero, string compte = Agent)
    => await Poster<RepriseDemande>(RoutesSocleDemandes.Reprendre, new DemandeVisee(numero), compte);
async Task<(HttpStatusCode Code, ResultatDemande? R, string Brut)> Interrompre(string numero, int etape, string saisie, string compte = Agent)
    => await Poster<ResultatDemande>(RoutesSocleDemandes.Interrompre, new InterruptionDemande(numero, etape, saisie), compte);
async Task<ActiviteAgents> Activite(RechercheActivite q, string compte = Agent)
{
    var (code, a, brut) = await Poster<ActiviteAgents>(RoutesSocleDemandes.Activite, q, compte);
    return code == HttpStatusCode.OK && a is not null ? a : throw new InvalidOperationException($"activite : {(int)code} {brut}");
}
async Task<HistoriqueDemande> Historique(string numero, string compte = Agent)
{
    var (code, h, brut) = await Poster<HistoriqueDemande>(RoutesSocleDemandes.Historique, new DemandeVisee(numero), compte);
    return code == HttpStatusCode.OK && h is not null ? h : throw new InvalidOperationException($"historique {numero} : {(int)code} {brut}");
}
async Task<string> Ligne(string numero, string colonnes)
    => await Val($"SELECT CONCAT_WS('|', {colonnes}, NULL) FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", ("@n", numero));   // NULL : une colonne seule
string Motif(string brut)
{
    try { return JsonDocument.Parse(brut).RootElement.GetProperty("motif").GetString() ?? ""; } catch { return brut; }
}

// ============================================================ TRA-002 (activite) : joue d'abord, sur les sessions posees ci-dessus

Console.WriteLine("--- TRA-002 : controler l'activite d'un agent (CTRLACT)");
var semaine = new RechercheActivite(new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 6));
var toute = await Activite(semaine);
Exiger(toute.Nombre == 4 && string.Join(",", toute.Lignes.Select(l => $"{l.Agent}:{l.Numero}")) ==
       "BANC Agent:D2600000003,MARTIN Paul:D2600000005,MARTIN Paul:D2600000005,NODROIT Zoe:D2600000006"
       && toute.Lignes[0] is { Processus: "DCA", Etat: "V", EtatLibelle: "Validée", Dossier: "2018B00003", Poste: "PCBANC/banc.agent" }
       && toute.Lignes[0].Debut == new DateTime(2026, 3, 2, 9, 0, 0) && toute.Lignes[0].Fin == new DateTime(2026, 3, 2, 9, 10, 0),
    $"TRA-002 CA04 : les sessions de la periode (date effective du 02 au 06/03), par agent puis heure de debut, avec demande, traitement, etat, " +
    $"dossier, poste ; la session du 09/03 hors periode n'y est pas ({toute.Nombre} : {string.Join(", ", toute.Lignes.Select(l => $"{l.Agent} {l.Numero}"))})");
var martin = await Activite(semaine with { Agent = "banc.second" });
Exiger(martin.Nombre == 2 && martin.Lignes.All(l => l.Agent == "MARTIN Paul") && martin.Lignes.Select(l => l.Poste).Distinct().Count() == 2,
    "TRA-002 CA04 : l'agent choisi est compare par NOM et PRENOM (ULT_CTRLACT) : ses deux fiches (IdV2 102 et 103) comptent ensemble");
Exiger((await Activite(semaine with { Agent = "banc.agent" })).Nombre == 1,
    "TRA-002 CA04 (jumeau) : un autre agent ne voit que ses sessions (1)");
var filtres = new[]
{
    (await Activite(semaine with { Processus = "IMMAT" })).Nombre, (await Activite(semaine with { Etat = "I" })).Nombre,
    (await Activite(semaine with { Service = Convert.ToInt32(await Val("SELECT Id FROM soc.Service WHERE Abrege = 'GREF'"), CultureInfo.InvariantCulture) })).Nombre,
    (await Activite(semaine with { Service = Convert.ToInt32(await Val("SELECT Id FROM soc.Service WHERE Abrege = 'EXPL'"), CultureInfo.InvariantCulture) })).Nombre,
    (await Activite(semaine with { Dossier = "2018B00003" })).Nombre,
    (await Activite(new RechercheActivite(new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 9)))).Nombre,
};
Exiger(filtres.SequenceEqual([1, 2, 2, 2, 1, 1]),
    $"TRA-002 CA04 : filtres traitement (IMMAT : 1), etat de la demande (I : 2), service de l'agent (GREF : 2, EXPL : 2), dossier (1), periode du 09/03 (1) " +
    $"({string.Join(", ", filtres)})");
var sansPeriode = await Activite(new RechercheActivite(null, null));
var aLEnvers = await Activite(new RechercheActivite(new DateOnly(2026, 3, 6), new DateOnly(2026, 3, 2)));
Exiger(sansPeriode is { Nombre: 0, Lignes.Length: 0, Message: { } m1 } && m1.Contains("période", StringComparison.Ordinal)
       && sansPeriode.Agents.Length == 4 && sansPeriode.Services.Length == 2 && sansPeriode.Etats.Length == 10
       && aLEnvers is { Nombre: 0, Message: { } m2 } && m2.Contains("à l'envers", StringComparison.Ordinal),
    $"TRA-002 CA04 : la periode est obligatoire, et dans l'ordre (« {sansPeriode.Message} » ; « {aLEnvers.Message} ») ; les listes de l'ecran sont rendues");
var fevrier = new RechercheActivite(new DateOnly(2026, 2, 10), new DateOnly(2026, 2, 10));
var trop = await Activite(fevrier);
var juste = await Activite(fevrier with { Processus = "MODIF" });
Exiger(trop is { Nombre: 601, Lignes.Length: 0, Message: { } m3 } && m3.Contains("601", StringComparison.Ordinal),
    $"TRA-002 CA05 : au-dela de {RoutesSocleDemandes.PlafondActivite} sessions, le nombre seul et aucune ligne (ULT_NBACTIVITE : NB > 600) (« {trop.Message} »)");
Exiger(juste is { Nombre: 600, Lignes.Length: 600 },
    $"TRA-002 CA05 (jumeau) : 600 sessions (traitement MODIF), toutes listees ({juste.Nombre}, {juste.Lignes.Length} lignes)");
var refusActivite = await Poster<ActiviteAgents>(RoutesSocleDemandes.Activite, semaine, Limite);
Exiger(refusActivite.Code == HttpStatusCode.Forbidden && Motif(refusActivite.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'CTRLACT'.",
    $"TRA-002 CA06 : sans la fonction CTRLACT, l'activite est refusee ({(int)refusActivite.Code} « {Motif(refusActivite.Brut)} ») ; avec, rendue (ci-dessus)");

// ============================================================ TRA-001 : retrouver une demande et corriger ses informations

Console.WriteLine("--- TRA-001 : retrouver une demande et corriger ses informations (MDEMANDE)");
async Task<DemandesLues> Chercher(string texte)
{
    var req = new HttpRequestMessage(HttpMethod.Post, RoutesEcransMain.Pour(RoutesEcransMain.Demandes, Greffe))
    { Content = JsonContent.Create(new RechercheDemandes(texte, null, null, null, null, [], false, 50)) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, Agent);
    var r = await http.SendAsync(req);
    return (await r.Content.ReadFromJsonAsync<DemandesLues>(json))!;
}
string Numeros(DemandesLues l) => string.Join(",", l.Lignes.Select(d => d.Numero));
var parNumero = await Chercher("D2600000001");
var parDossier = await Chercher("2019B00001");
var parNom = await Chercher("ALPHA");
Exiger(Numeros(parNumero) == "D2600000001" && Numeros(parDossier) == "D2600000001" && Numeros(parNom) == "D2600000001",
    $"TRA-001 CA01 : une demande se retrouve par son numero, son numero de dossier ou un mot de son nom ({Numeros(parNumero)} / {Numeros(parDossier)} / {Numeros(parNom)})");

var f1 = await Fiche("D2600000001");
Exiger(f1 is { Nom: "Immatriculation - ALPHA BANC", Dossier: "2019B00001", Processus: "IMMAT", ProcessusLibelle: "Immatriculation", Etat: "Q",
               EtatLibelle: "Qualifiée", EnCours: false, Agent: "BANC Agent", ProcessusModifiable: true, PeutCorriger: true, SaisieGardee: false }
       && string.Join(",", f1.EtatsPossibles.Select(e => e.Valeur)) == "Q,T,X" && f1.EtatsPossibles[1].Libelle == "Terminée"
       && f1.Empreinte.Length == 20,
    $"TRA-001 CA02 : la fiche de la demande (nom, dossier, traitement, etat, agent) avec les etats permis d'une qualifiee (Q, T, X : " +
    $"{string.Join(", ", f1.EtatsPossibles.Select(e => e.Libelle))}) et le traitement modifiable");
var f3 = await Fiche("D2600000003");
var fLimite = await Fiche("D2600000001", Limite);
Exiger(string.Join(",", f3.EtatsPossibles.Select(e => e.Valeur)) == "V" && !f3.ProcessusModifiable && f3.Validation == new DateTime(2026, 3, 2)
       && !fLimite.PeutCorriger,
    "TRA-001 CA02 : une validee ne change ni d'etat ni de traitement ; un agent sans MDEMANDE lit la fiche mais ne peut pas la corriger");

// CA03 : corriger, puis relire apres rechargement (une nouvelle lecture, rien de garde).
var debut = DateTime.Now.AddSeconds(-2);
var c1 = await Corriger(new CorrectionDemande("D2600000001", f1.Empreinte, Nom: "Immatriculation - ALPHA BANC SARL", Libelle: "Immatriculation ALPHA",
                                              LibelleEcran: "ALPHA BANC SARL", Dossier: "2019B00099", Liaison: "L2026000123"));
var relue = await Fiche("D2600000001");
Exiger(c1.Code == HttpStatusCode.OK && c1.R is { Fait: true, Fiche: not null }
       && relue is { Nom: "Immatriculation - ALPHA BANC SARL", Libelle: "Immatriculation ALPHA", LibelleEcran: "ALPHA BANC SARL", Dossier: "2019B00099",
                     Liaison: "L2026000123", Etat: "Q" }
       && relue.Empreinte != f1.Empreinte,
    $"TRA-001 CA03 : la demande est corrigee (nom, libelle, libelle ecran, dossier affecte, liaison) et RELUE apres rechargement ({c1.R?.Message})");
Exiger(await Ligne("D2600000001", "DMND_NOM, DMND_NUM_INDICATIF, DMND_NUM_LIAISON, DMND_LIBELLE_ECRAN") ==
       "Immatriculation - ALPHA BANC SARL|2019B00099|L2026000123|ALPHA BANC SARL"
       && await Ligne("D2600000001", "CONVERT(char(8), DMND_DATE_MODIFICATION, 112)") == "20260301",
    "TRA-001 CA03 : ecrit dans v2.DEMANDE ; l'etat n'a pas change, DMND_DATE_MODIFICATION non plus (le declencheur T_DEMANDE_VALIDATION de RIG v2)");
Exiger(await Val($"SELECT CONCAT_WS('|', LRPGN_NUM_LIGNE, LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_ID_UTLST, LRPGN_SERVEUR_APPLI, IIF(LRPGN_HEURE_FIN IS NULL, 'ouverte', 'close')) " +
                 $"FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000001")}") == "1|Q|101|RIG v3/banc.agent/Processus:MDEMANDE|close"
       && await Val($"SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'demande' AND Objet = 'la demande D2600000001' AND Verbe = 'a modifie' " +
                    "AND Ecran = 'Demandes' AND Avant LIKE '%ALPHA BANC\"%' AND Apres LIKE '%ALPHA BANC SARL%'") == "1",
    "TRA-001 CA03 : la correction a sa ligne au rapport general (M_DMD : close, a l'etat de la demande) et au journal des gestes (avant, apres)");
Exiger(Numeros(await Chercher("SARL")) == "D2600000001" && Numeros(await Chercher("2019B00099")) == "D2600000001" && Numeros(await Chercher("2019B00001")) == "",
    "TRA-001 CA01 : la demande corrigee se retrouve par ses nouvelles informations, plus par l'ancien dossier");

// CA06 : une demande modifiee depuis qu'on l'a ouverte (autre agent, autre poste, RIG v2) est refusee ; rien n'est ecrit.
var avantRefus = await Ligne("D2600000001", "DMND_NOM, DMND_LIBELLE, DMND_ETAT_DEMANDE");
var perimee = await Corriger(new CorrectionDemande("D2600000001", f1.Empreinte, Nom: "Ecrasee par une fiche perimee"));
await Sql("UPDATE v2.DEMANDE SET DMND_LIBELLE = 'Change par RIG v2', DMND_DATE_MODIFICATION = DATEADD(second, 1, DMND_DATE_MODIFICATION) " +
          "WHERE DMND_NUM_DEMANDE = 'D2600000001'");
var apresV2 = await Corriger(new CorrectionDemande("D2600000001", relue.Empreinte, Nom: "Ecrasee apres RIG v2"));
Exiger(perimee is { Code: HttpStatusCode.UnprocessableEntity, R: { Fait: false, Message: { } mp } } && mp.Contains("a été ouverte ou modifiée", StringComparison.Ordinal)
       && apresV2 is { Code: HttpStatusCode.UnprocessableEntity, R.Fait: false }
       && await Ligne("D2600000001", "DMND_NOM") == "Immatriculation - ALPHA BANC SARL" && avantRefus.StartsWith("Immatriculation - ALPHA BANC SARL|", StringComparison.Ordinal)
       && await Val($"SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000001")}") == "1",
    $"TRA-001 CA06 : une correction partie d'une version perimee (la sienne, ou apres une ecriture de RIG v2) est refusee, rien n'est ecrit (ULT_CTRMDMODIF : « {perimee.R?.Message} »)");
var fraiche = await Fiche("D2600000001");
var c1b = await Corriger(new CorrectionDemande("D2600000001", fraiche.Empreinte, Libelle: "Immatriculation ALPHA (corrigee)"));
Exiger(c1b.R is { Fait: true } && await Ligne("D2600000001", "DMND_LIBELLE") == "Immatriculation ALPHA (corrigee)",
    "TRA-001 CA06 (jumeau) : rouverte, la meme demande se corrige");

// CA05 : le traitement ne change que pour une demande arrivee ou qualifiee, vers un traitement connu.
var f2 = await Fiche("D2600000002");
var inconnu = await Corriger(new CorrectionDemande("D2600000002", f2.Empreinte, Processus: "INCONNU"));
var versModif = await Corriger(new CorrectionDemande("D2600000002", f2.Empreinte, Processus: "MODIF"));
var valideeProc = await Corriger(new CorrectionDemande("D2600000003", f3.Empreinte, Processus: "IMMAT"));
Exiger(inconnu.R is { Fait: false } && versModif.R is { Fait: true, Fiche.Processus: "MODIF" } && await Ligne("D2600000002", "DMND_CODE_PROSS") == "MODIF"
       && valideeProc.R is { Fait: false, Message: { } mv } && mv.Contains("ne se change pas", StringComparison.Ordinal) && await Ligne("D2600000003", "DMND_CODE_PROSS") == "DCA",
    $"TRA-001 CA05 : le traitement d'une demande arrivee change (IMMAT -> MODIF), pas vers un traitement inconnu, ni celui d'une validee (« {valideeProc.R?.Message} »)");

// CA04 : l'etat ne passe que par les chemins de RIG v2 (ULT_CTRETADMD, cas « M »).
async Task<bool> PasserEtat(string numero, string etat) => (await Corriger(new CorrectionDemande(numero, (await Fiche(numero)).Empreinte, Etat: etat))).R?.Fait == true;
var etats = new Dictionary<string, bool>
{
    ["V->T"] = await PasserEtat("D2600000003", "T"),
    ["A->V"] = await PasserEtat("D2600000002", "V"),
    ["A->Q"] = await PasserEtat("D2600000002", "Q"),
    ["Idemat->T"] = await PasserEtat("D2600000004", "T"),
    ["Idemat->Q"] = await PasserEtat("D2600000004", "Q"),
    ["I->T"] = await PasserEtat("D2600000005", "T"),
    ["R->V"] = await PasserEtat("D2600000006", "V"),
    ["Qencaissement->X"] = await PasserEtat("D2600000012", "X"),
    ["Qpartage->X"] = await PasserEtat("D2600000013", "X"),
};
Exiger(etats is { } e && !e["V->T"] && !e["A->V"] && e["A->Q"] && !e["Idemat->T"] && e["Idemat->Q"] && e["I->T"] && e["R->V"] && !e["Qencaissement->X"] && e["Qpartage->X"],
    $"TRA-001 CA04 : etats permis -- V fige, A -> Q (pas V), I -> Q ou T, mais pas T avec une formalite dematerialisee ni X avec un encaissement " +
    $"a elle seule, R -> V ({string.Join(", ", etats.Select(x => $"{x.Key} {(x.Value ? "oui" : "non")}"))})");
Exiger(await Ligne("D2600000003", "DMND_ETAT_DEMANDE") == "V" && await Ligne("D2600000004", "DMND_ETAT_DEMANDE") == "Q"
       && await Val("SELECT IIF(DMND_DATE_VALIDATION IS NULL, 'sans', 'datee') FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000006'") == "datee",
    "TRA-001 CA04 : un passage refuse n'ecrit rien (la validee reste V) ; une reservee validee recoit sa date de validation (T_DEMANDE_VALIDATION)");

// CA07 : le droit (fonction MDEMANDE de RIG v2).
var avantLimite = await Ligne("D2600000010", "DMND_NOM, DMND_ETAT_DEMANDE");
var refusLimite = await Corriger(new CorrectionDemande("D2600000010", (await Fiche("D2600000010")).Empreinte, Nom: "Par un agent sans droit"), Limite);
Exiger(refusLimite.Code == HttpStatusCode.Forbidden && Motif(refusLimite.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'MDEMANDE'."
       && await Ligne("D2600000010", "DMND_NOM, DMND_ETAT_DEMANDE") == avantLimite,
    $"TRA-001 CA07 : sans la fonction MDEMANDE, la correction est refusee et rien n'est ecrit (« {Motif(refusLimite.Brut)} ») ; avec, faite (CA03)");

// CA08 : une demande en cours se corrige, avec l'avertissement de RIG v2 ; les longueurs de RIG v2.
var f7 = await Fiche("D2600000007");
var enCoursCorrigee = await Corriger(new CorrectionDemande("D2600000007", f7.Empreinte, LibelleEcran: "ETA (en cours)"));
var tropLong = await Corriger(new CorrectionDemande("D2600000010", (await Fiche("D2600000010")).Empreinte, LibelleEcran: new string('x', 36)));
Exiger(enCoursCorrigee.R is { Fait: true, Avertissement: { } av } && av.Contains("en cours par l'utilisateur MARTIN Paul", StringComparison.Ordinal)
       && tropLong.R is { Fait: false, Message: { } ml } && ml.Contains("35 caractères au plus", StringComparison.Ordinal),
    $"TRA-001 CA08 : une demande en cours se corrige avec l'avertissement (« {enCoursCorrigee.R?.Avertissement} ») ; un libelle ecran de 36 caracteres est refuse");

// ============================================================ LOT 4 du plan-9ec7f16d : la trace de « Modifier », l'action RCS, « Corriger » (XDEMANDE)

Console.WriteLine("--- MDEMANDE et XDEMANDE : la demande du passage, l'action RCS, la correction");
await Sql("""
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('RA1', 2026, 'ALC', 2, 'r', '', 6, 1);
    INSERT INTO rec.TypeDemande (Reference, Nom, Libelle, Niveau, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto, AffichageDistribution, PrioriteGroupe, RegistreArrivee)
    VALUES ('RCS', 'RCS', 'Registre', 1, '', 0, 0, 0, 0, 0, 0), ('MODIFRCS', 'MODIFRCS', 'Modifications', 3, '', 0, 0, 0, 0, 0, 0);
    INSERT INTO rec.TypeDemande (Reference, Nom, Libelle, Niveau, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto, AffichageDistribution, PrioriteGroupe, RegistreArrivee, IdActivite, IdDomaine)
    SELECT v.Code, v.Code, v.Code, 4, '', 0, 0, 0, 0, 0, 0, a.Id, d.Id FROM (VALUES ('MB1'), ('MD1')) AS v (Code)
    CROSS JOIN (SELECT Id FROM rec.TypeDemande WHERE Reference = 'MODIFRCS') AS a CROSS JOIN (SELECT Id FROM rec.TypeDemande WHERE Reference = 'RCS') AS d;
    UPDATE rec.TypeDemande SET Reference = 'MODIF' WHERE Reference = 'MODIFRCS';
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2) SELECT v.Code, v.Code, 'PROCVB6' FROM (VALUES ('MB1'), ('MD1')) AS v (Code)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction AS f WHERE f.Code = v.Code);
    INSERT INTO rcs.TypeRcs (Code) SELECT 'D1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRcs WHERE Code = 'D1');
    INSERT INTO rcs.MotifImmatriculation (Code) SELECT '1' WHERE NOT EXISTS (SELECT 1 FROM rcs.MotifImmatriculation WHERE Code = '1');
    INSERT INTO rcs.Dossier (NumeroGestion, TypeRcs, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES ('2026D00001', 'D1', '20260101', '1', '20260101', '1');
    """);
async Task<(HttpStatusCode Code, ResultatDemande? R, string Brut)> CorrigerX(string numero, CorrectionDemande c, string compte = Agent)
{
    var (_, fiche, _) = await Poster<FicheDemande>(RoutesSocleDemandes.Fiche, new DemandeVisee(numero) { Correction = true }, compte);
    return await Corriger(c with { Numero = numero, Empreinte = fiche!.Empreinte, Correction = c.Correction ?? new ChampsCorrection(null, null, null, null, null, null, null) }, compte);
}
async Task<string> EtatsX(string numero)
    => string.Join(",", (await Poster<FicheDemande>(RoutesSocleDemandes.Fiche, new DemandeVisee(numero) { Correction = true }, Agent)).Corps!.EtatsPossibles.Select(e => e.Valeur));
async Task<string> Trace(string code, string corrigee) => await Val($"""
    SELECT CONCAT_WS('|', t.DMND_NOM, t.DMND_ETAT_DEMANDE, t.DMND_FOCUS, t.DMND_ARRIVEE_SAISIE, t.DMND_EDITION, t.DMND_NOM_UTILISATEUR, t.DMND_ID_UTLST,
           IIF(t.DMND_DATE_VALIDATION IS NULL, 'sans', 'validee'), a.ARRV_MODE_ARRIVEE, IIF(t.DMND_ID_AFFRE IS NULL, 'sans', 'affaire'),
           (SELECT STRING_AGG(CONCAT(l.LRPGN_NUM_LIGNE, l.LRPGN_ETAT_DEMANDE_SORTIE), ',') FROM v2.LIGNE_RAPP_GENE AS l WHERE l.LRPGN_ID_DMND = t.DMND_ID_DMND))
    FROM v2.DEMANDE AS t LEFT JOIN v2.ARRIVEE AS a ON a.ARRV_ID_ARRV = t.DMND_ID_ARRV
    WHERE t.DMND_CODE_PROSS = '{code}' AND t.DMND_ID_AUTRE = {await Val($"SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = '{corrigee}'")}
    """);

await Demande("D2600000101", "Modification au guichet", "A", false, "MB1", null, 101, 14);
var qualifiee = await Corriger(new CorrectionDemande("D2600000101", (await Fiche("D2600000101")).Empreinte, Dossier: "2026D00001", Liaison: "J00254412182", Processus: "MD1", Etat: "Q"));
Exiger(qualifiee.R is { Fait: true } && await Trace("MDEMANDE", "D2600000101") == "D2600000101|V|1|0|0|RIG v3/banc.agent|101|validee|PTT|affaire|1V",
    $"MDEMANDE : le passage laisse sa demande, validee, nommee de la demande corrigee, comme D2630100040 de RIG_DEV ({await Trace("MDEMANDE", "D2600000101")} ; {qualifiee.R?.Message})");
Exiger(await Val("""
           SELECT CONCAT_WS('|', d.DMND_NOM_UTILISATEUR, s.NumeroGestion, a.NumeroArrivee, CONVERT(char(10), a.DateArrivee, 103), a.CodeProcessus, a.EtatAction, p.PSSGC_CFE,
                  p.PSSGC_NUM_LIAISON, p.PSSGC_ETAT_CFE, p.PSSGC_DIRECT)
           FROM v2.DEMANDE AS d JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC JOIN rcs.Dossier AS s ON s.Id = d.DMND_ID_DSRCS
           LEFT JOIN v2.PASSAGE_CFE AS p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe WHERE d.DMND_NUM_DEMANDE = 'D2600000101'
           """) == "RIG v3/banc.agent/Processus:MDEMANDE|2026D00001|26r000001|01/03/2026|MD1|2|J|J00254412182|0|0",
    "MDEMANDE : une demande du registre recoit son dossier, son action (numero d'arrivee, processus, etat 2) et son passage CFE (0CTGR, 5NUM_RA1, passage 568551)");
await Demande("D2600000102", "Facture hors registre", "Q", false, "IMMAT", null, 101, 15);
var horsRegistre = await Corriger(new CorrectionDemande("D2600000102", (await Fiche("D2600000102")).Empreinte, Liaison: "J00254412183"));
Exiger(horsRegistre.R is { Fait: true } && await Val("SELECT COUNT(*) FROM v2.PASSAGE_CFE") == "1" && await Val("SELECT COUNT(DMND_ID_ACTRC) FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000102'") == "0",
    "MDEMANDE (jumeau) : une demande hors du registre n'a ni action ni passage CFE");

await Demande("D2600000103", "Validee facturee", "V", false, "MB1", null, 101, 16, validee: new DateTime(2026, 3, 2));
await Demande("D2600000104", "Reclamation", "N", false, "MB1", null, 101, 17);
await Demande("D2600000105", "Validee INPI", "V", false, "MB1", null, 101, 18, validee: new DateTime(2026, 3, 2));
await Demande("D2600000106", "Reclamation INPI", "N", false, "MB1", null, 101, 18);
await Demande("D2600000107", "Interrompue seule", "I", false, "MB1", null, 101, 19);
await Demande("D2600000108", "Mere", "I", false, "MB1", null, 101, 19);
await Demande("D2600000109", "Fille", "Q", false, "MB1", null, 101, 19);
await Demande("D2600000110", "Qualifiee facturee", "Q", false, "MB1", null, 101, 20);
await Sql("""
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES ('26-000103', 'D2600000103'), ('26-000110', 'D2600000110');
    INSERT INTO v2.DEMAT_LIASSE_CFE (DMTLCF_ORIGINE, DMTLCF_CODE_EMETTEUR, DMTLCF_ID_DMND)
    SELECT 'INPI_FORMA', 'J0001', DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE IN ('D2600000105', 'D2600000106');
    UPDATE v2.DEMANDE SET DMND_ID_DMND_MERE = (SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000108') WHERE DMND_NUM_DEMANDE = 'D2600000109';
    INSERT INTO rcs.Action (NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES ('26r000777', '20260301', 'MB1', '1');
    UPDATE v2.DEMANDE SET DMND_ID_ACTRC = (SELECT Id FROM rcs.Action WHERE NumeroArrivee = '26r000777') WHERE DMND_NUM_DEMANDE = 'D2600000109';
    INSERT INTO tra.Interruption (IdDemande, NumeroDemande, Etape, Saisie, Agent, InterrompueLe)
    SELECT DMND_ID_DMND, DMND_NUM_DEMANDE, 1, '{}', 'banc.agent', '20260301' FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000107';
    """);
var etatsX = string.Join(" ", await EtatsX("D2600000103"), await EtatsX("D2600000104"), await EtatsX("D2600000105"), await EtatsX("D2600000106"), await EtatsX("D2600000109"), await EtatsX("D2600000110"));
Exiger(etatsX == "V,T N,A,I,O,Q,R,T,W V N,Q Q,T Q",
    $"XDEMANDE : les etats de RIG v2 (ULT_CTRETADMD « X » puis ULT_CTR_ETADMN) -- validee facturee : T ; reclamation : tout sauf X et V ; INPI validee : figee, " +
    $"INPI reclamee : Q ; qualifiee : T, facturee : figee ({etatsX})");
var rouverte = await CorrigerX("D2600000107", new CorrectionDemande("", "", Nom: "Rouverte", Etat: "Q")
    { Correction = new ChampsCorrection("26-1/A26-2", "PC/agent", true, true, null, true, "raison") });
Exiger(rouverte.R is { Fait: true } && await Ligne("D2600000107", "DMND_NOM, DMND_ETAT_DEMANDE, DMND_LES_NUMEROS, DMND_NOM_UTILISATEUR, DMND_ARRIVEE_SAISIE, DMND_EDITION, DMND_INHIBEE")
           == "Rouverte|Q|26-1/A26-2|PC/agent|1|1|0" && await Val("SELECT COUNT(*) FROM tra.Interruption WHERE NumeroDemande = 'D2600000107'") == "0"
       && await Trace("XDEMANDE", "D2600000107") == "D2600000107|V|1|0|0|RIG v3/banc.agent|101|validee|PTT|affaire|1V"
       && await Val("SELECT COUNT(*) FROM soc.Journal WHERE Objet = 'la demande D2600000107' AND Avant LIKE '%Interrompue seule%' AND Apres LIKE '%Rouverte%'") == "1",
    $"XDEMANDE : la correction ecrit ses champs, efface la saisie gardee d'une demande qui n'attend plus (9VAL_DMND), laisse sa demande et garde l'ancienne valeur au journal ({rouverte.R?.Message})");
var mere = await CorrigerX("D2600000108", new CorrectionDemande("", "", Etat: "X"));
var fille = await CorrigerX("D2600000107", new CorrectionDemande("", "", Etat: "X"));
Exiger(mere.R is { Fait: false, Message: { } mMere } && mMere.Contains("autres demandes liées", StringComparison.Ordinal) && fille.R is { Fait: false },
    $"XDEMANDE : une demande qui en a d'autres liees ne se supprime pas (« {mere.R?.Message} »), une qualifiee non plus");
var autreProcessus = await CorrigerX("D2600000109", new CorrectionDemande("", "", Processus: "MD1"));
Exiger(autreProcessus.R is { Fait: true } && await Val("SELECT CONCAT(CodeProcessus, EtatAction) FROM rcs.Action WHERE NumeroArrivee = '26r000777'") == "MD11",
    "XDEMANDE : le traitement change suit dans l'action, dont l'etat ne bouge pas (ULT_9CDPROCACT)");
var sansX = await Poster<ResultatDemande>(RoutesSocleDemandes.Corriger, new CorrectionDemande("D2600000107", "x", Nom: "y")
    { Correction = new ChampsCorrection(null, null, null, null, null, null, null) }, Limite);
Exiger(sansX.Code == HttpStatusCode.Forbidden && Motif(sansX.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'XDEMANDE'.",
    $"XDEMANDE : sans sa fonction, la correction est refusee ({(int)sansX.Code} « {Motif(sansX.Brut)} »)");

// ============================================================ LOT 2 du plan-30d57fd7 : l'evenement attendu, l'agent, l'arrivee au registre, la liasse XML

Console.WriteLine("--- MDEMANDE : l'evenement attendu, l'agent, l'arrivee au registre, ce qui suit le traitement et le dossier ; la liasse XML");
var qualifiee2 = await Fiche("D2600000101");
Exiger(qualifiee2.Modification is { AuRegistre: true, Agent: 101, Evenements.Length: 0, ArriveeRegistre: { } arriveeLue } complement && arriveeLue == new DateTime(2026, 3, 1)
       && complement.Agents.Any(a => a is { Valeur: "102", Libelle: "MARTIN Paul" }) && string.Join(",", complement.TypesEvenement.Select(x => x.Valeur)) == "RINFO,VDA"
       && complement.Motifs.Single(m => m.Valeur == "9LIB").Texte == "Veuillez" && (await Poster<FicheDemande>(RoutesSocleDemandes.Fiche, new DemandeVisee("D2600000101") { Correction = true })).Corps!.Modification is null,
    "MDEMANDE : la fiche donne l'agent et ses choix, l'arrivee au registre, les types et motifs utilisables ; celle de XDEMANDE, non");
var attendu = await Corriger(new CorrectionDemande("D2600000101", qualifiee2.Empreinte)
{
    Agent = 102, ArriveeRegistre = new DateTime(2026, 2, 27),
    Evenements = [new EvenementAttendu(null, "RINFO", true, null, null, "ignoree", [], [new MotifAttendu(null, "9LIB", "Donne le fonds"), new MotifAttendu(null, "TJOUIS", "")])],
});
async Task<string> Attendus() => await Val($"""
    SELECT STRING_AGG(CONCAT_WS('|', e.EVNAT_TYPE_EVENEMENT, e.EVNAT_ETAT, ISNULL(CONVERT(varchar(8), e.EVNAT_DATE_TRANSMIS, 112), '-'), ISNULL(e.EVNAT_DEMANDE_ATTENDUE, '-'),
               m.MTFEV_NUM_ORDRE, m.MTFEV_CODE_MOTIF, m.MTFEV_TEXTE_MOTIF), ';') WITHIN GROUP (ORDER BY m.MTFEV_NUM_ORDRE)
    FROM v2.EVENEMENT_ATTENDU AS e JOIN v2.MOTIF_EVENEMENT AS m ON m.MTFEV_ID_EVNAT = e.EVNAT_ID_EVNAT WHERE e.EVNAT_ID_DMND = {Id("D2600000101")}
    """);
Exiger(attendu.R is { Fait: true } && await Attendus() == "RINFO|1|-|-|1|9LIB|Donne le fonds;RINFO|1|-|-|2|TJOUIS|Copie du justificatif"
       && await Ligne("D2600000101", "DMND_ID_UTLST") == "102" && await Val("SELECT CONVERT(char(10), DateArrivee, 103) FROM rcs.Action WHERE NumeroArrivee = '26r000001'") == "27/02/2026",
    $"MDEMANDE : un evenement attendu se cree sans date de transmission, comme 262595 de RIG_DEV, un motif sans texte prend son libelle developpe (3CDD) ; l'agent et l'arrivee au registre changent ({await Attendus()} ; {attendu.R?.Message})");
await Sql($"INSERT INTO v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE) SELECT EVNAT_ID_EVNAT, '20260305 10:00', 'N' FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = {Id("D2600000101")}");
var avecSuite = await Fiche("D2600000101");
var ev = avecSuite.Modification!.Evenements.Single();
var regularisee = await Corriger(new CorrectionDemande("D2600000101", avecSuite.Empreinte)
    { Evenements = [ev with { Suites = [ev.Suites[0] with { Reception = new DateTime(2026, 3, 9), Suite = "triche", Traitement = null }], Motifs = [ev.Motifs[1] with { Texte = "Bail" }] }] });
Exiger(ev.Suites is [{ Suite: "Réclamation", Reception: null }] && regularisee.R is { Fait: true } && await Attendus() == "RINFO|1|-|-|2|TJOUIS|Bail"
       && await Val("SELECT CONCAT_WS('|', EVATDT_ETAT_DEMANDE, CONVERT(char(16), EVATDT_DATE_TRAITEMENT, 120), CONVERT(char(8), EVATDT_DATE_RECEPTION, 112)) FROM v2.EVENEMENT_ATTENDU_DETAIL") == "N|2026-03-05 10:00|20260309"
       && await Val("SELECT COUNT(*) FROM soc.Journal WHERE Objet = 'la demande D2600000101' AND Avant LIKE '%Donne le fonds%' AND Apres LIKE '%Bail%'") == "1",
    "MDEMANDE : la reception de la regularisation se saisit, la suite et sa date se lisent seulement ; un motif se corrige ou se retire, l'ancienne valeur reste au journal");
var typeFaux = await Corriger(new CorrectionDemande("D2600000101", (await Fiche("D2600000101")).Empreinte) { Evenements = [new EvenementAttendu(null, "RIEN", true, null, null, null, [], [])] });
var futur = await Corriger(new CorrectionDemande("D2600000101", (await Fiche("D2600000101")).Empreinte) { ArriveeRegistre = DateTime.Today.AddDays(40) });
Exiger(typeFaux.R is { Fait: false } && futur.R is { Fait: false } && await Val($"SELECT COUNT(*) FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = {Id("D2600000101")}") == "1",
    $"MDEMANDE (jumeau) : un type inconnu, une arrivee dans le futur sont refuses (« {typeFaux.R?.Message} » ; « {futur.R?.Message} »)");

var traces = await Val("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'MDEMANDE'");
var telle = await Corriger(new CorrectionDemande("D2600000101", (await Fiche("D2600000101")).Empreinte));
Exiger(telle.R is { Fait: true, Message: { } sansRien } && sansRien.Contains("sans changement", StringComparison.Ordinal)
       && await Val("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'MDEMANDE'") == (int.Parse(traces, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture),
    $"MDEMANDE : enregistree sans changement, la demande laisse quand meme sa trace, comme 14 des 24 passages tires au hasard ({telle.R?.Message})");

await Sql("""
    UPDATE rec.TypeDemande SET Libelle = 'Modification MB1', LibelleEcran = 'Modif MB1' WHERE Reference = 'MB1';
    UPDATE rec.TypeDemande SET Libelle = 'Modification MD1', LibelleEcran = 'Modif MD1' WHERE Reference = 'MD1';
    INSERT INTO rcs.Personne (Nature) VALUES (N'Morale');
    INSERT INTO rcs.Adresse (Localite) VALUES (N'Grenoble');
    INSERT INTO rcs.Identite (IdPersonne, EstCourante, IdAdresse, Denomination) SELECT MAX(p.Id), 1, (SELECT MAX(Id) FROM rcs.Adresse), N'SOCIETE DU BANC AVEC UN NOM DE PLUS DE TRENTE-CINQ LETTRES' FROM rcs.Personne AS p;
    UPDATE rcs.Dossier SET IdIdentite = (SELECT MAX(Id) FROM rcs.Identite) WHERE NumeroGestion = '2026D00001';
    """);
await Demande("D2600000120", "Arrivee a qualifier", "A", false, "MB1", null, 101, 14);
await Sql("UPDATE v2.DEMANDE SET DMND_LIBELLE = 'Modification MB1' WHERE DMND_NUM_DEMANDE = 'D2600000120'");
var f120 = await Fiche("D2600000120");
// L'ecran envoie toute la fiche : ce que l'agent n'a pas touche y est, tel que lu.
var suivie = await Corriger(new CorrectionDemande("D2600000120", f120.Empreinte, f120.Nom, f120.Libelle, f120.LibelleEcran, "2026D00001", "J4412184", "MD1", f120.Etat));
Exiger(suivie.R is { Fait: true } && await Ligne("D2600000120", "DMND_ETAT_DEMANDE, DMND_LIBELLE, DMND_LIBELLE_ECRAN, DMND_NOM, IIF(DMND_ID_ADRBS IS NULL, 'sans', 'adresse')")
           == "Q|Modification MD1|Modif MD1|SOCIETE DU BANC AVEC UN NOM DE PLUS|adresse",
    $"MDEMANDE : le traitement choisi donne ses libelles et qualifie une demande arrivee (0CP_CTGR, 0CTGR), le dossier donne son nom, coupe a 35, et son adresse (0NOM_DMD) ({await Ligne("D2600000120", "DMND_ETAT_DEMANDE, DMND_LIBELLE, DMND_LIBELLE_ECRAN, DMND_NOM")} ; {suivie.R?.Message})");
Exiger(DateTime.Parse(await Ligne("D2600000120", "CONVERT(varchar(23), DMND_DATE_MODIFICATION, 126)"), CultureInfo.InvariantCulture) >= debut,
    "MDEMANDE (jumeau de CA03) : l'etat change, DMND_DATE_MODIFICATION aussi");
await Demande("D2600000121", "Arrivee gardee", "A", false, "MB1", null, 101, 14);
var f121 = await Fiche("D2600000121");
var gardee = await Corriger(new CorrectionDemande("D2600000121", f121.Empreinte, "Mon nom", "Mon libelle", f121.LibelleEcran, "2026D00001", f121.Liaison, "MD1", f121.Etat));
var inconnuDossier = await Corriger(new CorrectionDemande("D2600000121", (await Fiche("D2600000121")).Empreinte, Dossier: "1999D09999"));
Exiger(gardee.R is { Fait: true } && await Ligne("D2600000121", "DMND_NOM, DMND_LIBELLE") == "Mon nom|Mon libelle" && inconnuDossier.R is { Fait: false, Message: { } mDossier } && mDossier.StartsWith("Aucun dossier du registre", StringComparison.Ordinal) && await Ligne("D2600000121", "DMND_NUM_INDICATIF") == "2026D00001",
    $"MDEMANDE (jumeau) : un nom et un libelle saisis restent ceux de l'agent ; un dossier inconnu du registre est refuse (« {inconnuDossier.R?.Message} »)");

await Sql($"""
    UPDATE v2.DEMAT_LIASSE_CFE SET DMTLCF_XML = '<liasse><nom>BANC</nom></liasse>', DMTLCF_XML_PAIEMENT = '<paiement/>' WHERE DMTLCF_ID_DMND = {Id("D2600000105")};
    INSERT INTO v2.DEMAT_MAJFO (MAJFO_ID_DMTLCF, MAJFO_XML_FONCTIONNEL) SELECT DMTLCF_ID_DMTLCF, '<suite/>' FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMND = {Id("D2600000105")};
    """);
var liasse = (await Poster<LiassesDemande>(RoutesSocleDemandes.Liasses, new DemandeVisee("D2600000105") { Correction = true })).Corps!;
var sansLiasse = (await Poster<LiassesDemande>(RoutesSocleDemandes.Liasses, new DemandeVisee("D2600000101"))).Corps!;
var liasseInterdite = await Poster<LiassesDemande>(RoutesSocleDemandes.Liasses, new DemandeVisee("D2600000105") { Correction = true }, Limite);
Exiger(string.Join(";", liasse.Fichiers.Select(f => f.Titre + "=" + f.Contenu)) == "Liasse=<liasse><nom>BANC</nom></liasse>;Liasse, mise à jour 1=<suite/>;Paiement=<paiement/>"
       && sansLiasse is { Fichiers.Length: 0, Message.Length: > 0 } && liasseInterdite.Code == HttpStatusCode.Forbidden,
    $"X_EDI : la liasse XML de la demande, ses mises a jour et son paiement se lisent, tels que recus ; sans liasse, l'ecran le dit ; sans la fonction, 403 ({string.Join(", ", liasse.Fichiers.Select(f => f.Titre))})");

// ============================================================ TRA-021 : interrompre une demande, la reprendre la ou on l'a laissee

Console.WriteLine("--- TRA-021 : interrompre une demande et la reprendre");
var idAffaire10 = await Val($"SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000010'");
var r1 = await Reprendre("D2600000010");
Exiger(r1 is { Code: HttpStatusCode.OK, R: { Fait: true, Etape: null, Saisie: null, Dossier: "2020B00010", Processus: "IMMAT" } }
       && await Ligne("D2600000010", "DMND_EN_COURS, DMND_ID_UTLST, DMND_ETAT_DEMANDE, DMND_NOM_UTILISATEUR") == "1|101|Q|RIG v3/banc.agent"
       && await Val($"SELECT CONCAT_WS('|', LRPGN_NUM_LIGNE, IIF(LRPGN_HEURE_FIN IS NULL, 'ouverte', 'close'), LRPGN_ID_UTLST) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000010")}") == "1|ouverte|101"
       && await Val($"SELECT AFFRE_ID_UTLST_EN_COURS FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = {idAffaire10}") == "101",
    $"TRA-021 CA03 : « Traiter » une demande qualifiee : en cours au nom de l'agent, une session ouverte au rapport general, l'affaire verrouillee ({r1.R?.Message})");

const string Saisie = """{"etapes":{"DEMANDE":[{"DMND_NOM":"Reprise - KAPPA BANC","DMND_LIBELLE_ECRAN":"KAPPA"}],"DIRIGEANT":[{"NOM":"DURAND"},{"NOM":"MARTIN"}]}}""";
var i1 = await Interrompre("D2600000010", 2, Saisie);
Exiger(i1 is { Code: HttpStatusCode.OK, R.Fait: true }
       && await Ligne("D2600000010", "DMND_ETAT_DEMANDE, DMND_EN_COURS") == "I|0"
       && await Val($"SELECT CONCAT_WS('|', LRPGN_ETAT_DEMANDE_SORTIE, IIF(LRPGN_HEURE_FIN IS NULL, 'ouverte', 'close')) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000010")} AND LRPGN_NUM_LIGNE = 1") == "I|close"
       && await Val($"SELECT ISNULL(CONVERT(varchar(10), AFFRE_ID_UTLST_EN_COURS), 'libre') FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = {idAffaire10}") == "libre"
       && await Val($"SELECT CONCAT_WS('|', Etape, Agent, IIF(Saisie = @s, 'meme saisie', 'autre')) FROM tra.Interruption WHERE NumeroDemande = 'D2600000010'", ("@s", Saisie)) == "2|banc.agent|meme saisie"
       && await Val("SELECT COUNT(*) FROM soc.Journal WHERE Objet = 'la demande D2600000010' AND Apres LIKE '%\"etat\":\"I\"%'") == "1",
    $"TRA-021 CA01 : interrompue : etat I, plus en cours, la session close a « I », l'affaire deverrouillee, la saisie et l'etape gardees, au journal ({i1.R?.Message})");

var r2 = await Reprendre("D2600000010");
Exiger(r2 is { Code: HttpStatusCode.OK, R: { Fait: true, Etape: 2, Saisie: Saisie, InterrompueLe: not null } }
       && await Ligne("D2600000010", "DMND_ETAT_DEMANDE, DMND_EN_COURS") == "I|1"
       && await Val($"SELECT CONCAT_WS('|', LRPGN_NUM_LIGNE, IIF(LRPGN_HEURE_FIN IS NULL, 'ouverte', 'close')) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000010")} AND LRPGN_NUM_LIGNE = 2") == "2|ouverte",
    $"TRA-021 CA03 : reprise, la demande rend son etape (3e, rang 2) et sa saisie telles qu'interrompues ; une 2e session s'ouvre ; elle reste « I » jusqu'a sa sortie ({r2.R?.Message})");
var i2 = await Interrompre("D2600000010", 4, """{"etapes":{"CONTROLE":[{"MENTION":"a revoir"}]}}""");
var rAutre = await Reprendre("D2600000010", Second);
Exiger(i2.R?.Fait == true && rAutre.R is { Fait: true, Etape: 4, Saisie: { } sa } && sa.Contains("a revoir", StringComparison.Ordinal)
       && await Val("SELECT COUNT(*) FROM tra.Interruption WHERE NumeroDemande = 'D2600000010'") == "1"
       && await Ligne("D2600000010", "DMND_ID_UTLST") == "102",
    "TRA-021 CA03 : la saisie est gardee dans la base du greffe : un AUTRE agent (autre poste) reprend a la derniere etape interrompue (5e), une ligne par demande");

// CA02 : les refus d'interruption ; rien n'est ecrit.
var pasEnCours = await Interrompre("D2600000001", 0, "{}");
var chezUnAutre = await Interrompre("D2600000010", 1, "{}");                 // en cours chez MARTIN Paul (reprise ci-dessus)
var illisible = await Interrompre("D2600000010", 1, "{pas du json", Second);
Exiger(pasEnCours.R is { Fait: false, Message: { } mpc } && mpc.Contains("n'est pas en cours", StringComparison.Ordinal)
       && chezUnAutre.R is { Fait: false, Message: { } mca } && mca.Contains("par l'utilisateur MARTIN Paul", StringComparison.Ordinal)
       && illisible.R is { Fait: false } && await Ligne("D2600000010", "DMND_ETAT_DEMANDE, DMND_EN_COURS") == "I|1"
       && await Val("SELECT Etape FROM tra.Interruption WHERE NumeroDemande = 'D2600000010'") == "4",
    $"TRA-021 CA02 : refus -- une demande qui n'est pas en cours, en cours chez un autre agent (« {chezUnAutre.R?.Message} »), une saisie illisible ; rien n'est ecrit");
var parLui = await Interrompre("D2600000010", 1, "{}", Second);
Exiger(parLui.R?.Fait == true && await Ligne("D2600000010", "DMND_EN_COURS") == "0",
    "TRA-021 CA02 (jumeau) : l'agent qui l'a en cours l'interrompt");

// CA04 : les refus de reprise de RIG v2 (_ReprendreProcessus, Affaire.VerrouillageAffaire) ; rien n'est ecrit.
var dejaEnCours = await Reprendre("D2600000007");
var validee = await Reprendre("D2600000003");
var verrouillee = await Reprendre("D2600000008");
var arrivee = await Reprendre("D2600000016");
Exiger(dejaEnCours.R?.Message == "Vous ne pouvez pas traiter une demande qui est déjà en cours d'exécution par l'utilisateur MARTIN Paul."
       && validee.R?.Message == "Cette demande ne peut pas être traitée."
       && verrouillee.R?.Message == $"Vous ne pouvez pas ouvrir le processus car l'affaire {await Val("SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = 'D2600000008'")} est verrouillée par banc.second."
       && arrivee.R is { Fait: false, AQualifier: true }
       && new[] { dejaEnCours.Code, validee.Code, verrouillee.Code, arrivee.Code }.All(c => c == HttpStatusCode.UnprocessableEntity)
       && await Val($"SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE IN ('D2600000003', 'D2600000008', 'D2600000016') AND DMND_EN_COURS = 1") == "0",
    $"TRA-021 CA04 : refus -- deja en cours (le nom de l'agent), validee, affaire verrouillee par un autre, arrivee a qualifier d'abord ; rien n'est ecrit");

// CA05 : une demande inhibee reprend sans sa saisie (modeReprise = !DMND_INHIBEE).
var inhibee = await Reprendre("D2600000009");
Exiger(inhibee.R is { Fait: true, Etape: null, Saisie: null, Message: { } mi } && mi.Contains("inhibée", StringComparison.Ordinal),
    $"TRA-021 CA05 : une demande inhibee est reprise sans sa saisie gardee (« {inhibee.R?.Message} »)");

// CA06 : le droit = le traitement de la demande (« Vous n'etes pas autorise a executer le processus 'X'. »).
var requi = await Reprendre("D2600000015");
var arriveeSansDroit = await Reprendre("D2600000016", Limite);
Exiger(requi.Code == HttpStatusCode.Forbidden && Motif(requi.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'REQUI'."
       && arriveeSansDroit.Code == HttpStatusCode.Forbidden && Motif(arriveeSansDroit.Brut).Contains("'MDEMANDE'", StringComparison.Ordinal)
       && await Ligne("D2600000015", "DMND_EN_COURS") == "0",
    $"TRA-021 CA06 : sans le droit du traitement de la demande, ni reprise ni interruption (« {Motif(requi.Brut)} ») ; une arrivee demande MDEMANDE ; avec, faite (CA03)");

// CA07 : deux agents qui reprennent la meme demande au meme instant : un seul la prend.
var deux = await Task.WhenAll(Reprendre("D2600000011", Agent), Reprendre("D2600000011", Second));
Exiger(deux.Count(x => x.R?.Fait == true) == 1 && deux.Count(x => x.R?.Message?.Contains("déjà en cours", StringComparison.Ordinal) == true) == 1
       && await Val($"SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {Id("D2600000011")}") == "1",
    $"TRA-021 CA07 : deux reprises simultanees de la meme demande : une seule passe, l'autre est refusee, une seule session ouverte " +
    $"({string.Join(" / ", deux.Select(x => x.R?.Message))})");

// ============================================================ TRA-002 : l'historique de traitement d'une demande

Console.WriteLine("--- TRA-002 : l'historique de traitement d'une demande (RAP_DEM)");
var h10 = await Historique("D2600000010");
Exiger(h10 is { Numero: "D2600000010", Etat: "Interrompue" } && h10.Lignes.Length == 3
       && string.Join(",", h10.Lignes.Select(l => $"{l.Ligne}:{l.EtatSortie}")) == "1:I,2:I,3:I"
       && h10.Lignes[0] is { EtatSortieLibelle: "Interrompue", Agent: "BANC Agent", Poste: "RIG v3/banc.agent", Debut: not null, Fin: not null, Le: not null }
       && h10.Lignes[2].Agent == "MARTIN Paul",
    $"TRA-002 CA01 : le rapport general d'une demande, ligne par ligne dans l'ordre : numero, date, etat en sortie, debut, fin, poste, agent " +
    $"({string.Join("; ", h10.Lignes.Select(l => $"{l.Ligne} {l.EtatSortieLibelle} {l.Agent}"))})");
var h1 = await Historique("D2600000001");
var h7 = await Historique("D2600000007");
Exiger(h1.Lignes.Length == 2 && h1.Lignes.All(l => l.EtatSortie == "Q" && l.Fin is not null)
       && h7.Lignes.Length == 2 && h7.Lignes[0] is { EtatSortie: "", EtatSortieLibelle: "", Fin: null, Poste: "PCMARTIN/paul.martin" },
    "TRA-002 CA02 : chaque geste de la V3 sur la demande y est (correction, reprise, interruption), et une session encore ouverte de RIG v2 sans etat de sortie");
var refusRapport = await Poster<HistoriqueDemande>(RoutesSocleDemandes.Historique, new DemandeVisee("D2600000010"), Limite);
var absente = await Poster<HistoriqueDemande>(RoutesSocleDemandes.Historique, new DemandeVisee("D2699999999"));
Exiger(refusRapport.Code == HttpStatusCode.Forbidden && Motif(refusRapport.Brut) == "Vous n'êtes pas autorisé à exécuter le processus 'RAP_DEM'."
       && absente.Code == HttpStatusCode.NotFound,
    $"TRA-002 CA03 : sans la fonction RAP_DEM, le rapport est refuse (« {Motif(refusRapport.Brut)} ») ; une demande absente : 404");

// ============================================================ Le point d'entree des lots 6 (arrivees) et 7 (affaires)

Console.WriteLine("--- Point d'entree des lots 6 et 7 : creer, rattacher (DemandesDuGreffe)");
var distributeur = app.Services.GetRequiredService<DistributeurNumeros>();
var idAgent = Convert.ToInt32(await Val("SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.agent'"), CultureInfo.InvariantCulture);
var moi = new Appelant(idAgent, "banc.agent", "Agent BANC", false, false, false);
async Task<T> DansUnGeste<T>(Func<GesteEnCours, Task<T>> faire)
{
    await using var cn = new SqlConnection(b.Connexion);
    await cn.OpenAsync();
    await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
    var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), moi, DateTime.Now, distributeur);
    var t = await faire(geste);
    await tx.CommitAsync();
    return t;
}
var (creee, refusCreation) = await DansUnGeste(g => DemandesDuGreffe.CreerAsync(g, "IMMAT", "Q", "Arrivee guichet - RHO BANC", "2021B00042", CancellationToken.None));
Exiger(creee is not null && refusCreation is null && Numeros(await Chercher(creee.Numero)) == creee.Numero
       && (await Fiche(creee.Numero)) is { Nom: "Arrivee guichet - RHO BANC", Dossier: "2021B00042", Etat: "Q", Processus: "IMMAT" }
       && (await Historique(creee.Numero)).Lignes is [{ Ligne: 1, EtatSortie: "" }],
    $"point d'entree : DemandesDuGreffe.CreerAsync cree la demande ({creee?.Numero}) par le chemin commun du socle ; l'ecran Demandes la retrouve, sa fiche et son rapport la montrent");
var ancienneAffaire = creee!.IdAffaire;
var (trace, refusRattacher) = await DansUnGeste(g => DemandesDuGreffe.RattacherAffaireAsync(g, creee.Numero, 17, CancellationToken.None));
var (_, verrouAutre) = await DansUnGeste(g => DemandesDuGreffe.RattacherAffaireAsync(g, creee.Numero, 7, CancellationToken.None));
Exiger(trace is { Verbe: "a modifie" } && refusRattacher is null && await Ligne(creee.Numero, "DMND_ID_AFFRE") == "17"
       && await Val($"SELECT ISNULL(CONVERT(varchar(10), AFFRE_ID_UTLST_EN_COURS), 'libre') FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = {ancienneAffaire}") == "libre"
       && verrouAutre is { } va && va.Contains("verrouillée par banc.second", StringComparison.Ordinal),
    $"point d'entree : DemandesDuGreffe.RattacherAffaireAsync rattache la demande a l'affaire 17, libere l'ancienne ({ancienneAffaire}), refuse une affaire verrouillee par un autre (« {verrouAutre} »)");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseDemandesCheck : VERT" : $"TransverseDemandesCheck : ROUGE ({echecs.Count} echec(s))");
return echecs.Count == 0 ? 0 : 1;
