using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

// Banc du LOT 6 du plan « Reconstruction de RIG — phase 3 : socle commun des metiers et documents » (plan-78e3a1ea, 20/12/2026) :
// TRA-004 (enregistrer un pli a l'arrivee et creer ses demandes) et TRA-005 (rechercher une arrivee et editer le registre des arrivees).
// Et SED-015 CA05 (lot 35) : un pli enregistre pour un greffe d'outre-mer est date a SON heure, jamais a celle du serveur.
//
// Les CAxx sont DEDUITS DES SOURCES V2 et numerotes par le lot (le carnet R\carnet\socle-transverse.json n'est pas sur ce poste, decision du
// chef du plan) : « a recaler sur le carnet », liste dans docs/reconstruction/transverse-arrivees.md. Un controle par critere, qui cite son
// id ; tout refus a son jumeau accepte. TRA-004 CA08 et TRA-005 CA05 (l'ecran) sont dans web/src/ecrans/EcranArrivee.test.tsx ; TRA-005 CA06
// (une arrivee ouvre sa demande, lot 48) est ici pour la page et le serveur, et la-bas pour le clic.
//
// OU IL ECRIT : le SQL Server LOCAL seulement (docker compose up -d), sa base jetable (BaseJetable), supprimee en sortie. Toutes les
// migrations du depot y sont jouees ; c'est a la fois la base commune (catalogue, comptes) et la base V3 du greffe T001. Les tables v2.*
// sont creees aux types de RIG_DEV (RigDatabase\dbo\Tables\*.sql) ; le pli de reference est A2616200061 de RIG_DEV (lu le 20/12/2026).

// fix-ok: causes mesurées des retouches du banc -- le jeu manquait des colonnes réelles de RIG (v2.FACTURE, IdAction, GDRG_FICHIER_PDF, quatre bit de MAQUETTE), le SQL Server du conteneur est en UTC (comparaison à l'heure du poste), un pli porte deux arrivées (A2616200061/060 de RIG_DEV).

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

const string Greffe = "T001";
const string Agent = @"AMITEL\banc.agent";      // BANC Agent, IdV2 101, role BANC (fonction ARRIVEE)
const string Limite = @"AMITEL\banc.limite";    // NODROIT Zoe, IdV2 104, role LIMITE (aucune fonction)
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var maintenant = DateTime.Now;
var jour = DateOnly.FromDateTime(maintenant);

await using var b = await BaseJetable.CreerAsync("TransverseArriveesCheck");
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

// ============================================================ 0. LA BASE : comptes, fonction ARRIVEE, tables V2, types, dossiers

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('T001', 'GREF', N'Greffe');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc TransverseArrivees'), ('LIMITE', 'Banc : admis sans fonction');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT v.IdV2, v.Compte, v.Nom, v.Prenom, v.Abrege, 'M.', 'T001', s.Id, v.Desactive
    FROM (VALUES (101, 'banc.agent', 'BANC', 'Agent', 'BAGT', 0), (102, 'banc.second', 'MARTIN', 'Paul', 'PMAR', 0),
                 (104, 'banc.limite', 'NODROIT', 'Zoe', 'ZNOD', 0), (105, 'banc.parti', 'DEPART', 'Leo', 'LDEP', 1))
         AS v (IdV2, Compte, Nom, Prenom, Abrege, Desactive)
    CROSS JOIN soc.Service s;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, CASE WHEN CompteWindows IN ('banc.agent', 'banc.second') THEN 'BANC' ELSE 'LIMITE' END FROM soc.Compte;
    IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'ARRIVEE') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('ARRIVEE', N'Saisie des arrivées', 'DLL');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'ARRIVEE');

    INSERT INTO rcs.ModeArrivee (Code, Libelle, LibelleAbrege, EstActif) VALUES ('PTT', 'Courrier', 'PTT', 1), ('ACC', 'Accueil', 'ACC', 1), ('AUT', 'Autre', 'AUT', 1), ('EDI', 'Edi', 'EDI', 0);
    CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int IDENTITY(7069000, 1) NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NOT NULL,
        ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NOT NULL DEFAULT (0),
        ARRV_CASE_COURRIER varchar(10) NULL);
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(5499000, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL, AFFRE_ID_UTLST_EN_COURS int NULL);
    -- Ce que la recherche des demandes (ecran Demandes, LectureDemandes.cs) joint, aux types de RIG_DEV (banc TransverseDemandesCheck).
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NULL, FACTU_ID_CLIEN int NULL,
        FACTU_DATE_CREATION datetime NULL);
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY);
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_ENCMT int NULL, VENTI_ID_AFFRE int NULL);
    CREATE TABLE v2.DEMAT_DCA (DMTDCA_ID_DMTDCA int NOT NULL PRIMARY KEY, DMTDCA_ID_DMND int NULL);
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
        LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE int NOT NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
        LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NOT NULL, LRPGN_SERVEUR_APPLI varchar(255) NULL);
    CREATE TABLE v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMTLCF_ID_DMND int NULL, DMTLCF_ID_DSRCS int NULL,
        DMTLCF_NUM_GESTION varchar(10) NULL, DMTLCF_ORIGINE varchar(16) NULL, DMTLCF_ARCHIVAGE_ETAT varchar(2) NULL, DMTLCF_DATE_CREATION datetime NOT NULL,
        DMTLCF_ETAT_TRAITEMENT varchar(2) NULL);
    CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_DATE_CREATION datetime NOT NULL,
        DMTDAS_ETAT_TRAITEMENT varchar(2) NOT NULL, DMTDAS_CODE_EMETTEUR varchar(20) NOT NULL, DMTDAS_NUM_CREFO varchar(30) NOT NULL, DMTDAS_SIREN varchar(9) NULL,
        DMTDAS_NUM_GESTION varchar(10) NULL, DMTDAS_ARCHIVAGE_ETAT varchar(2) NULL);
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int IDENTITY(3930401, 1) NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_DATE_CREATION datetime NULL,
        DMNED_PHASE_TRAITEMENT varchar(10) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL,
        DMNED_TYPE_GENERATION varchar(32) NULL, DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL, DMNED_NUM_DOCUMENT_FLUX varchar(50) NULL,
        DMNED_CODE_ENTITE_SOURCE varchar(16) NULL, DMNED_VALEUR_ID_SOURCE varchar(40) NULL, DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL,
        DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL, DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL, DMNED_IMPRESSION bit NULL,
        DMNED_AFF_AVANT_IMPRESSION bit NULL, DMNED_LOT varchar(255) NULL, DMNED_CODE_PROCESSUS varchar(40) NULL, DMNED_LIBELLE_SOURCE varchar(100) NULL,
        DMNED_TYPE_DOCUMENT varchar(30) NULL, DMNED_OBSERVATION varchar(255) NULL, DMNED_NOMBRE_EXEMPLAIRE smallint NULL, DMNED_UTILISATEUR varchar(32) NULL);
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL, PRMED_LIBELLE_DOCUMENT varchar(100) NULL,
        PRMED_TYPE_GENERATION varchar(32) NULL, PRMED_LISTE varchar(max) NULL, PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_IMPRESSION bit NULL);
    INSERT INTO v2.PARAMETRE_EDITION VALUES
        ('LOT2_ATTES_PROV', N'Attestation provisoire de dépôt', N'Attestation provisoire de dépôt', 'FUSION_RIG', NULL, 'LOT2_ATTES_PROV', 1),
        ('LOT2_ARRIVEE_1_IMP', N'Bordereau de numérisation', N'Bordereau de numérisation', 'FUSION_CRYSTAL_NET', NULL, 'LOT2_ARRIVEE_1_IMP', 1);
    -- Le nombre de bordereaux de numerisation : un reglage du greffe, dans soc.Reglage (SOC-003 ; PARAMETRAGE de RIG v2, plus lu dans v2 : lot 40).
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (N'ARRIVEE_NB_EX_BDXNUM', N'Nombre de bordereaux de numérisation', N'2');
    CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(3930001, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
        GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL, GDRG_REFERENCE varchar(100) NULL,
        GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_NB_PAGE int NULL);
    -- MAQUETTE aux colonnes de la copie de RIG_DEV (sys.columns, 20/12/2026) : quatre bit obligatoires sans defaut, que le schema du depot V2 n'a pas.
    CREATE TABLE v2.MAQUETTE (MQTT_CODE_MAQUETTE varchar(40) NOT NULL PRIMARY KEY, MQTT_NUM_DOCUMENT varchar(40) NULL, MQTT_LIBELLE varchar(32) NOT NULL,
        MQTT_EXTENSION varchar(10) NULL, MQTT_CODE_PROCESSUS_COMPATIBLE varchar(40) NULL, MQTT_TYPE_MAQUETTE varchar(30) NULL, MQTT_NUM_DOCUMENT_HTML varchar(40) NULL,
        MQTT_ENTETE_FORMAT_PLIEUSE bit NOT NULL, MQTT_NUM_DOCUMENT_DOCX varchar(40) NULL, MQTT_USE_DOCX bit NOT NULL, MQTT_INFO_ERREUR_CONVERSION varchar(max) NULL,
        MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE bit NOT NULL, MQTT_AFFICHER_VDOSSIER bit NOT NULL);
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(255) NULL, PRMED_NOM_MAJ varchar(255) NULL, PRMED_DE_NOM_MIN varchar(255) NULL,
        PRMED_DE_NOM_MAJ varchar(255) NULL, PRMED_VILLE_MIN varchar(255) NULL, PRMED_VILLE_MAJ varchar(255) NULL, PRMED_DE_VILLE_MIN varchar(255) NULL,
        PRMED_DE_VILLE_MAJ varchar(255) NULL, PRMED_ABREGE_MIN varchar(255) NULL, PRMED_ABREGE_MAJ varchar(255) NULL, PRMED_ADRESSE_MIN varchar(255) NULL,
        PRMED_ADRESSE_MAJ varchar(255) NULL, PRMED_ADRESSE_ENTETE1 varchar(255) NULL, PRMED_ADRESSE_ENTETE2 varchar(255) NULL,
        PRMED_TELEPHONE varchar(255) NULL, PRMED_TELECOPIE varchar(255) NULL, PRMED_ADRESSE_TRIBUNAL varchar(255) NULL);
    INSERT INTO v2.PARAM_EDITIONS VALUES ('Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE', 'Grenoble', 'GRENOBLE', 'de Grenoble', 'DE GRENOBLE',
        'Grenoble', 'GRENOBLE', 'Greffe du Tribunal de Commerce de Grenoble', 'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE',
        'GREFFE DU TRIBUNAL DE COMMERCE DE GRENOBLE', 'Palais de Justice Place Firmin Gautier - 38019 GRENOBLE CEDEX 1', '04.56.58.50.50', '04.56.58.50.00', 'Place Firmin Gautier');
    CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL, R_CODEGREFFE_DEVELOPPE_EDIT varchar(70) NULL);
    CREATE TABLE v2.TYPE_GREFFE (R_TYPEGREFFE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_TYPEGREFFE_NOM_GREFFE_MIN varchar(100) NULL,
        R_TYPEGREFFE_NOM_GREFFE_MAJ varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MIN varchar(100) NULL, R_TYPEGREFFE_NOM_TRIBUNAL_MAJ varchar(100) NULL);
    INSERT INTO v2.CODE_GREFFE VALUES ('T001', 'C', 'GTC Banc');
    INSERT INTO v2.TYPE_GREFFE VALUES ('C', 'Greffe du Tribunal de Commerce', 'GREFFE DU TRIBUNAL DE COMMERCE', 'Tribunal de Commerce', 'TRIBUNAL DE COMMERCE');

    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
    VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), N'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
    """);
// Le tribunal du greffe en tete du registre se lit dans ref.TypeGreffe et ref.Greffe depuis le lot 34 (GreffeEditions.TribunalAsync) : les
// lignes V2 ci-dessus y passent par le vrai moteur d'import (tests/Communs/ImportReferentiels.cs, decision du lot 30). Sans elles, TRA-005 CA03
// tombait sur main depuis 864a43bc (en-tete sans « Greffe du Tribunal de Commerce », rejoue sur e934967a par le lot 35).
await ImportReferentiels.ImporterAsync(b.Connexion, "TYPE_GREFFE", "CODE_GREFFE");

// Les types de demande (rec.TypeDemande, la CATEGORIE de RIG v2 ; RIG_DEV : IMMAT 736 niveau 2, A1_C 778 niveau 4 activite IMMAT, ARRIVEE 829,
// DAS 889, DCA 892, CERTIREG « Acte authentique » ; SaisieArrivee et Abrege comme ULT_COMBO_CATEGORIE les filtre).
await LiensDuJeu.PoserAsync(b.Connexion, () => Sql("""
    INSERT INTO rec.TypeDemande (Reference, Niveau, Abrege, Nom, Libelle, LibelleEcran, FamilleDossier, CreationDossier, AffichageTous,
                                 DistributionAuto, AffichageDistribution, PrioriteGroupe, SaisieArrivee, RegistreArrivee)
    VALUES ('IMMAT', 2, 'IMMAT', 'Immatriculation', 'immatriculations R,C,S,', 'immatriculations R,C,S,', 'A,B', 0, 0, 0, 0, 0, 1, 1),
           ('ARRIVEE', 4, 'ARRIVEE', 'Saisie des arrivees', 'Saisie des arrivees', 'Saisie des arrivees', NULL, 0, 0, 0, 0, 0, 0, 0),
           ('DAS', 4, 'DAS', 'DAS depot d''actes', 'DAS depot d''actes', 'DAS depot d''actes', 'B', 0, 0, 0, 0, 0, 1, 0),
           ('DCA', 4, 'DCA', 'DCA depot des comptes annuels', 'DCA depot des comptes annuels', 'DCA depot des comptes annuels', 'B', 0, 0, 0, 0, 0, 1, 0),
           ('CERTIREG', 4, 'CERTIREG', 'Acte authentique', 'Acte authentique', 'Acte authentique', NULL, 0, 0, 0, 0, 0, 1, 0),
           ('MASQUE', 4, NULL, 'Type sans abrege', 'Type sans abrege', 'Type sans abrege', NULL, 0, 0, 0, 0, 0, 1, 0);
    INSERT INTO rec.TypeDemande (Reference, Niveau, IdActivite, Abrege, Nom, Libelle, LibelleEcran, FamilleDossier, CreationDossier, AffichageTous,
                                 DistributionAuto, AffichageDistribution, PrioriteGroupe, SaisieArrivee, RegistreArrivee)
    SELECT 'A1_C', 4, Id, 'A1_C', 'A1_C Immatriculation A1 creation', 'A1_C Immatriculation A1 creation', 'A1_C Immatriculation A1', 'A', 0, 0, 0, 0, 0, 1, 1
    FROM rec.TypeDemande WHERE Reference = 'IMMAT';
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, Localite) VALUES (8801, 'GRENOBLE'), (8802, 'GRENOBLE');
    SET IDENTITY_INSERT rcs.Adresse OFF;
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (8701, 'Morale'), (8702, 'Physique');
    SET IDENTITY_INSERT rcs.Personne OFF;
    INSERT INTO rcs.Identite (IdPersonne, Civilite, Denomination, Patronyme, Prenom, IdAdresse)
    VALUES (8701, NULL, 'LA CREPE''RIT', NULL, NULL, 8801), (8702, 'M.', 'DUPONT JEAN', 'DUPONT', 'Jean', 8802);
    INSERT INTO rcs.Dossier (IdIdentite, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    SELECT e.Id, v.TypeRcs, v.Numero, '20200115', 'I', 0, '20200115', '1', 0, 0, 0, 0, 0
    FROM (VALUES ('LA CREPE''RIT', 'B', '2020B00030'), ('DUPONT JEAN', 'A', '2019A00001')) AS v (Denomination, TypeRcs, Numero)
    JOIN rcs.Identite e ON e.Denomination = v.Denomination;
    """));
var idType = async (string reference) => await Val("SELECT Id FROM rec.TypeDemande WHERE Reference = @r", ("@r", reference));
var idDossierB = await Val("SELECT Id FROM rcs.Dossier WHERE NumeroGestion = '2020B00030'");

// Le greffe T001 au catalogue : sa base V3 est cette base jetable.
var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
await Sql("INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
          "VALUES (@c, N'Greffe du banc', @s, 'RIG_BANC_T001', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
          ("@c", Greffe), ("@s", instance), ("@v3", b.Nom));
var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
authentification.Remove("Data Source");

// L'horloge du serveur : celle de la machine, sauf le temps du controle SED-015 CA05 (HorlogeBanc).
var horloge = new HorlogeBanc();
await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration[$"ConnectionStrings:{BaseRig.NomConnexion}"] = b.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    s.Services.AddSingleton<TimeProvider>(horloge);
});
await app.StartAsync();
var http = app.GetTestClient();
http.Timeout = TimeSpan.FromSeconds(120);

async Task<(HttpStatusCode Code, T? Corps, string Brut)> Poster<T>(string route, object corps, string compte = Agent) where T : class
{
    var req = new HttpRequestMessage(HttpMethod.Post, RoutesArrivees.Pour(route, Greffe)) { Content = JsonContent.Create(corps) };
    req.Headers.Add(RoutesIdentite.EnTeteCompte, compte);
    var r = await http.SendAsync(req);
    var brut = await r.Content.ReadAsStringAsync();
    T? lu = null;
    try { lu = JsonSerializer.Deserialize<T>(brut, json); } catch (JsonException) { }
    return (r.StatusCode, lu, brut);
}
Task<(HttpStatusCode Code, ResultatGeste? Corps, string Brut)> Pli(PliArrivee pli, string compte = Agent) => Poster<ResultatGeste>(RoutesArrivees.Plis, pli, compte);
async Task<string> Empreinte() => await Val("""
    SELECT CONCAT((SELECT COUNT(*) FROM v2.ARRIVEE), '/', (SELECT COUNT(*) FROM rcs.DemandeLiee), '/', (SELECT COUNT(*) FROM v2.AFFAIRE), '/',
                  (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '/', (SELECT COUNT(*) FROM v2.DEMAT_LIASSE_CFE), '/', (SELECT COUNT(*) FROM soc.Journal), '/',
                  (SELECT ISNULL(SUM(CONVERT(bigint, Chrono)), 0) FROM num.Compteur WHERE Type IN ('ARRD', 'DMD')))
    """);
DemandeDuPli Demande(string type, string nom, string? dossier = null, bool numerisation = false, int? designe = null, bool attestation = false)
    => new(type, nom, dossier, numerisation, designe, attestation);
var prefixeArrd = $"A{maintenant:yy}{maintenant.DayOfYear:000}";

// ============================================================ 1. TRA-004 — ENREGISTRER UN PLI ET CREER SES DEMANDES

// ---- Le pli de reference : un courrier (PTT) du jour, une demande DCA sur le dossier 2020B00030 (comme A2616200061 / D2616200074).
var (c1, r1, brut1) = await Pli(new PliArrivee(null, null, [Demande("DCA", "LA CREPE'RIT (02/06/2026)", "2020B00030")]));
Exiger(c1 == HttpStatusCode.OK && r1 is { Fait: true, Ids: [var numPli, var numMere, var numFille] } && numPli.StartsWith(prefixeArrd, StringComparison.Ordinal)
       && numMere.StartsWith("D", StringComparison.Ordinal) && numFille.StartsWith("D", StringComparison.Ordinal),
    $"TRA-004 CA01 : un pli enregistre rend son numero d'arrivee de la serie ARRD du jour ({prefixeArrd}…), puis la demande d'arrivee et la demande saisie ({c1}, « {r1?.Message ?? brut1} »)");
var numeroPli = r1?.Ids.ElementAtOrDefault(0) ?? "";
var numeroMere = r1?.Ids.ElementAtOrDefault(1) ?? "";
var numeroFille = r1?.Ids.ElementAtOrDefault(2) ?? "";
string IdArrivee(string numero) => $"(SELECT ARRV_ID_ARRV FROM v2.ARRIVEE WHERE ARRV_NUM_ARRIVEE = '{numero}')";
string IdDemande(string numero) => $"(SELECT Id FROM rcs.DemandeLiee WHERE NumeroDemande = '{numero}')";
Exiger(await Val($"SELECT CONCAT(ARRV_MODE_ARRIVEE, '|', ARRV_CASE_COURRIER, '|', ARRV_PAIEMENT_JOINT, '|', CASE WHEN ABS(DATEDIFF(minute, ARRV_DATEHEURE, @maintenant)) < 5 THEN 'maintenant' ELSE 'autre' END) FROM v2.ARRIVEE WHERE ARRV_NUM_ARRIVEE = @n", ("@n", numeroPli), ("@maintenant", DateTime.Now))
       == "PTT|A|0|maintenant",
    "TRA-004 CA01 : le pli sans mode est un courrier PTT (OPE_ARRIVEE.DoInitZoneSaisie), case « A », sans paiement, a l'instant de la saisie");

// La demande d'arrivee (point d'entree du lot 2) : ARRIVEE, validee, sa propre arrivee et sa propre affaire ; l'affaire du pli est celle de sa fille.
var mere = await Val($"""
    SELECT CONCAT(d.CodeFonction, '|', d.Etat, '|', d.Nom, '|', CASE WHEN d.IdTypeDemande = {await idType("ARRIVEE")} THEN 'cat' ELSE 'sans-cat' END, '|',
                  CASE WHEN d.IdArrivee <> p.ARRV_ID_ARRV THEN 'autre-arrivee' ELSE 'meme-arrivee' END, '|', a.ARRV_MODE_ARRIVEE, '|',
                  CASE WHEN a.ARRV_DATEHEURE = p.ARRV_DATEHEURE THEN 'meme-date' ELSE 'autre-date' END, '|',
                  CASE WHEN d.IdAffaire <> f.IdAffaire THEN 'sa-propre-affaire' ELSE 'affaires?' END, '|',
                  CASE WHEN d.ValideeLe IS NOT NULL THEN 'validee-le' ELSE 'sans-date' END)
    FROM rcs.DemandeLiee d JOIN v2.ARRIVEE a ON a.ARRV_ID_ARRV = d.IdArrivee
    CROSS JOIN v2.ARRIVEE p CROSS JOIN rcs.DemandeLiee f
    WHERE d.NumeroDemande = @m AND p.ARRV_NUM_ARRIVEE = @p AND f.NumeroDemande = @f
    """, ("@m", numeroMere), ("@p", numeroPli), ("@f", numeroFille));
Exiger(mere == "ARRIVEE|V|LA CREPE'RIT (02/06/2026)|cat|autre-arrivee|PTT|meme-date|sa-propre-affaire|validee-le",
    $"TRA-004 CA02 : la demande d'arrivee est au processus ARRIVEE, validee, nommee d'apres sa seule demande, sa propre arrivee au mode et a la date du pli, sa propre affaire (celle du pli se lit sur la demande fille) ({mere})");
Exiger(await Val($"SELECT CONCAT(COUNT(*), '|', MAX(LRPGN_ETAT_DEMANDE_SORTIE), '|', CASE WHEN MAX(LRPGN_HEURE_FIN) IS NULL THEN 'ouverte' ELSE 'close' END) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {IdDemande(numeroMere)}")
       == "1|V|close",
    "TRA-004 CA02 : la demande d'arrivee a sa ligne 1 du rapport general, close a V (RIG_DEV : D2616200073)");
var (cDem, _, brutDem) = await Poster<object>(RoutesEcransMain.Demandes, new RechercheDemandes(numeroMere, null, null, null, null, [], false, 50));
Exiger(cDem == HttpStatusCode.OK && brutDem.Contains(numeroMere, StringComparison.Ordinal),
    $"TRA-004 CA02 : la demande d'arrivee se retrouve dans l'ecran Demandes ({cDem})");

// La demande saisie : l'arrivee et l'affaire du pli, fille de la demande d'arrivee, le type donne categorie, processus, libelles et etat.
var fille = await Val($"""
    SELECT CONCAT(f.CodeFonction, '|', f.Etat, '|', f.LibelleEcran, '|', CASE WHEN f.IdTypeDemande = {await idType("DCA")} THEN 'cat' ELSE 'sans-cat' END, '|',
                  CASE WHEN f.IdArrivee = p.ARRV_ID_ARRV THEN 'arrivee-du-pli' ELSE 'autre-arrivee' END, '|',
                  CASE WHEN f.IdDemandeMere = m.Id THEN 'fille' ELSE 'orpheline' END, '|',
                  f.EstArriveeSaisie, f.EstEditee, '|', f.Nom, '|', f.NumeroIndicatif, '|', f.IdDossier, '|', c.IdV2)
    FROM rcs.DemandeLiee f JOIN soc.Compte c ON c.Id = f.IdCompte CROSS JOIN v2.ARRIVEE p CROSS JOIN rcs.DemandeLiee m
    WHERE f.NumeroDemande = @f AND p.ARRV_NUM_ARRIVEE = @p AND m.NumeroDemande = @m
    """, ("@f", numeroFille), ("@p", numeroPli), ("@m", numeroMere));
Exiger(fille == $"DCA|Q|DCA depot des comptes annuels|cat|arrivee-du-pli|fille|11|LA CREPE'RIT (02/06/2026)|2020B00030|{idDossierB}|101",
    $"TRA-004 CA03 : la demande saisie est a l'arrivee du pli, fille de la demande d'arrivee, DCA qualifiee (niveau 4), arrivee saisie et editee a 1, son dossier, l'agent ({fille})");
Exiger(await Val($"SELECT CONCAT(COUNT(*), '|', MAX(LRPGN_ETAT_DEMANDE_SORTIE), '|', CASE WHEN MAX(LRPGN_HEURE_FIN) IS NULL THEN 'ouverte' ELSE 'close' END) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {IdDemande(numeroFille)}")
       == "1||ouverte",
    "TRA-004 CA03 : la demande saisie a sa ligne 1 du rapport general OUVERTE (CreateLigneRappGene(false) ; RIG_DEV : D2616200074)");
Exiger(await Val($"SELECT COUNT(*) FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMND = {IdDemande(numeroFille)}") == "0"
       && await Val($"SELECT COUNT(*) FROM v2.DEMANDE_EDITION") == "0",
    "TRA-004 CA05 jumeau : sans numerisation ni attestation cochees, aucune ligne de dematerialisation ni edition");
Exiger(await Val($"SELECT COUNT(*) FROM soc.Journal WHERE Ecran = N'Arrivée du courrier' AND Famille = 'demande' AND Verbe = 'a cree' AND Objet IN (@a, @m) OR Objet LIKE @f",
                 ("@a", $"l'arrivée {numeroPli}"), ("@m", $"la demande d'arrivée {numeroMere}"), ("@f", $"la demande {numeroFille} %")) == "3",
    "TRA-004 CA07 : le geste va au journal dans sa transaction : le pli, la demande d'arrivee, la demande saisie");

// ---- Plusieurs demandes, une autre date : le nom de la demande d'arrivee (_GetNomDemande), l'etat « arrivee » d'un type de niveau 2.
var hier = jour.AddDays(-3);
var chronoAvant = await Val("SELECT Chrono FROM num.Compteur WHERE Type = 'ARRD'");
var (c2, r2, brut2) = await Pli(new PliArrivee("acc", hier, [
    Demande("DCA", "", "2020B00030"),
    Demande("IMMAT", "ACTE DUPONT ET ASSOCIES"),
    Demande("CERTIREG", "COURT"),
]));
var ids2 = r2?.Ids ?? [];
Exiger(c2 == HttpStatusCode.OK && ids2.Length == 5 && ids2[0].StartsWith(prefixeArrd, StringComparison.Ordinal)
       && await Val("SELECT Chrono FROM num.Compteur WHERE Type = 'ARRD'") == (int.Parse(chronoAvant, CultureInfo.InvariantCulture) + 2).ToString(CultureInfo.InvariantCulture),
    $"TRA-004 CA01 : un pli du {hier:dd/MM} prend un numero de la serie du JOUR de la saisie (Arrivee.cs:34) ; deux numeros ARRD par pli (le pli, l'arrivee de la demande d'arrivee) ({c2}, « {r2?.Message ?? brut2} »)");
Exiger(await Val("SELECT CONCAT(ARRV_MODE_ARRIVEE, '|', CONVERT(varchar(16), ARRV_DATEHEURE, 120)) FROM v2.ARRIVEE WHERE ARRV_NUM_ARRIVEE = @n", ("@n", ids2.ElementAtOrDefault(0) ?? ""))
       == $"ACC|{hier:yyyy-MM-dd} 00:00",
    "TRA-004 CA01 : le mode saisi « acc » est ACC, et la date choisie (un autre jour) est a minuit (le Ult_Date de RIG v2)");
Exiger(await Val("SELECT Nom FROM rcs.DemandeLiee WHERE NumeroDemande = @m", ("@m", ids2.ElementAtOrDefault(1) ?? "")) == "2020B00030/ACTE DUPON.../COURT",
    "TRA-004 CA02 : la demande d'arrivee de plusieurs demandes s'appelle « gestion/nom tronque a 10 et .../nom court » (_GetNomDemande, PROC_ARRIVEE.cs:142-166)");
Exiger(await Val($"SELECT CONCAT(Nom, '|', Etat) FROM rcs.DemandeLiee WHERE NumeroDemande = @a", ("@a", ids2.ElementAtOrDefault(2) ?? "")) == "LA CREPE'RIT|Q"
       && await Val($"SELECT Etat FROM rcs.DemandeLiee WHERE NumeroDemande = @a", ("@a", ids2.ElementAtOrDefault(3) ?? "")) == "A",
    "TRA-004 CA03 : sans nom, la demande prend la designation du dossier (MetierDossierRcs) ; un type de niveau 2 (IMMAT) est « arrivee » (A), un niveau 4 « qualifiee » (Q)");
Exiger(await Val($"SELECT COUNT(DISTINCT IdAffaire) FROM rcs.DemandeLiee WHERE NumeroDemande IN (@a, @b, @c)",
                 ("@a", ids2.ElementAtOrDefault(2) ?? ""), ("@b", ids2.ElementAtOrDefault(3) ?? ""), ("@c", ids2.ElementAtOrDefault(4) ?? "")) == "1",
    "TRA-004 CA03 : les demandes d'un meme pli partagent l'affaire du pli (OPE_ARRIVEE.MetierAffaire)");

// ---- Les refus de RIG v2 : rien d'ecrit, aucun numero consomme ; chacun a son jumeau accepte.
async Task Refus(string critere, PliArrivee pli, string message, string compte = Agent, HttpStatusCode code = HttpStatusCode.UnprocessableEntity)
{
    var avant = await Empreinte();
    var (c, r, brut) = await Pli(pli, compte);
    var lu = r?.Message ?? brut;
    Exiger(c == code && lu.Contains(message, StringComparison.Ordinal) && await Empreinte() == avant,
        $"{critere} : refuse ({(int)c}) au motif « {message} », rien d'ecrit, aucun numero consomme (« {lu} »)");
}
var une = Demande("CERTIREG", "UN ACTE");
await Refus("TRA-004 CA04 mode", new PliArrivee("EDI", null, [une]), "Le mode d'arrivée « EDI » n'est pas dans la liste des modes utilisables en saisie");
await Refus("TRA-004 CA04 aucune demande", new PliArrivee(null, null, []), "Un pli porte au moins une demande");
await Refus("TRA-004 CA04 plus de 99", new PliArrivee(null, null, [.. Enumerable.Repeat(une, 100)]), "Un pli porte au plus 99 demandes (100 saisies).");
await Refus("TRA-004 CA04 type obligatoire", new PliArrivee(null, null, [une, Demande(" ", "X")]), "« Type de demande » est obligatoire (demande n°2 du pli).");
await Refus("TRA-004 CA04 type hors liste", new PliArrivee(null, null, [Demande("ARRIVEE", "X")]), "Le type de demande « ARRIVEE » n'est pas dans la liste des types saisis à l'arrivée");
await Refus("TRA-004 CA04 type sans abrege", new PliArrivee(null, null, [Demande("MASQUE", "X")]), "Le type de demande « MASQUE » n'est pas dans la liste");
await Refus("TRA-004 CA04 nom obligatoire", new PliArrivee(null, null, [Demande("CERTIREG", "  ")]), "« Nom de la demande » est obligatoire (demande n°1 du pli).");
await Refus("TRA-004 CA04 dossier inconnu", new PliArrivee(null, null, [Demande("DCA", "X", "2099B99999")]), "Dossier RCS 2099B99999 introuvable dans la base du greffe");
await Refus("TRA-004 CA04 dossier inadapte", new PliArrivee(null, null, [Demande("A1_C", "X", "2020B00030")]),
            "Le dossier (de type B) est inadapté à ce type de demande (A).");
await Refus("TRA-004 CA04 numerisation fermee", new PliArrivee(null, null, [Demande("CERTIREG", "X", numerisation: true)]),
            "La numérisation n'est pas offerte au type « Acte authentique »");
await Refus("TRA-004 CA04 utilisateur designe inactif", new PliArrivee(null, null, [Demande("IMMAT", "X", numerisation: true, designe: 105)]),
            "L'utilisateur désigné (105) n'est pas un agent actif du greffe");
// Jumeaux acceptes : le dossier A sur un type de famille A ; la numerisation sur une formalite d'IMMAT (A1_C, par son activite).
var (cJ, rJ, brutJ) = await Pli(new PliArrivee(null, null, [Demande("A1_C", "", "2019A00001", numerisation: true, designe: 102)]));
Exiger(cJ == HttpStatusCode.OK && rJ is { Fait: true },
    $"TRA-004 CA04 jumeau : un dossier de type A sur une formalite A1 et la numerisation d'une formalite d'IMMAT sont acceptes (« {rJ?.Message ?? brutJ} »)");

// ---- Droit et identite (TRA-004 CA07).
await Refus("TRA-004 CA07 sans la fonction ARRIVEE", new PliArrivee(null, null, [une]), "Vous n'êtes pas autorisé à exécuter le processus 'ARRIVEE'.", Limite,
            HttpStatusCode.Forbidden);
var (cOk, _, _) = await Pli(new PliArrivee(null, null, [une]));
Exiger(cOk == HttpStatusCode.OK, "TRA-004 CA07 jumeau : le meme pli, par un agent qui a la fonction ARRIVEE, est enregistre");

// ---- La numerisation et les editions (TRA-004 CA05, CA06).
var (c5, r5, brut5) = await Pli(new PliArrivee(null, null, [
    Demande("IMMAT", "SCI DU PARC", numerisation: true, designe: 102, attestation: true),
    Demande("DAS", "DEPOT ACTES", "2020B00030", numerisation: true),
]));
var ids5 = r5?.Ids ?? [];
var numImmat = ids5.ElementAtOrDefault(2) ?? "";
var numDas = ids5.ElementAtOrDefault(3) ?? "";
Exiger(c5 == HttpStatusCode.OK && ids5.Length == 4, $"TRA-004 CA05 : un pli de deux demandes numerisees est enregistre (« {r5?.Message ?? brut5} »)");
var demat = await Val($"""
    SELECT CONCAT((SELECT c.IdV2 FROM soc.Compte AS c WHERE c.Id = d.IdCompte), '|', l.DMTLCF_ORIGINE, '|', l.DMTLCF_ARCHIVAGE_ETAT, '|', l.DMTLCF_ETAT_TRAITEMENT, '|',
                  CASE WHEN d.Parametre = CONCAT('TypeDemat=FOR;IdDemat=', l.DMTLCF_ID_DMTLCF) THEN 'parametre' ELSE ISNULL(d.Parametre, 'sans') END)
    FROM rcs.DemandeLiee d JOIN v2.DEMAT_LIASSE_CFE l ON l.DMTLCF_ID_DMND = d.Id WHERE d.NumeroDemande = @n
    """, ("@n", numImmat));
Exiger(demat == "102|ARRIVEE|1|1|parametre",
    $"TRA-004 CA05 : une IMMAT numerisee a l'utilisateur designe pour agent, une liasse CFE d'origine ARRIVEE en attente d'archivage, « TypeDemat=FOR;IdDemat=n » ({demat})");
var das = await Val($"""
    SELECT CONCAT((SELECT c.IdV2 FROM soc.Compte AS c WHERE c.Id = d.IdCompte), '|', s.DMTDAS_CODE_EMETTEUR, '|', s.DMTDAS_NUM_CREFO, '|', s.DMTDAS_ARCHIVAGE_ETAT, '|', s.DMTDAS_NUM_GESTION, '|',
                  CASE WHEN d.Parametre = CONCAT('TypeDemat=DAS;IdDemat=', s.DMTDAS_ID_DMTDAS) THEN 'parametre' ELSE ISNULL(d.Parametre, 'sans') END)
    FROM rcs.DemandeLiee d JOIN v2.DEMAT_DAS s ON s.DMTDAS_ID_DMND = d.Id WHERE d.NumeroDemande = @n
    """, ("@n", numDas));
Exiger(das == "101|ARRIVEE|0|1|2020B00030|parametre",
    $"TRA-004 CA05 : un DAS numerise sans utilisateur designe garde l'agent, et sa ligne DEMAT_DAS (emetteur ARRIVEE, CREFO « 0 », en attente) ({das})");
var editions = await Val($"""
    SELECT STRING_AGG(CONCAT(e.DMNED_CODE_MAQUETTE, ':', CASE WHEN e.DMNED_ID_DMND = m.Id AND e.DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(12), m.Id) THEN 'mere' ELSE '?' END,
                             ':', e.DMNED_REFERENCE_DESTINATAIRE, ':', e.DMNED_LIBELLE_SOURCE, ':', e.DMNED_CODE_ENTITE_SOURCE, ':', e.DMNED_PHASE_TRAITEMENT, ':',
                             ISNULL(e.DMNED_TYPE_DOCUMENT, '-'), ':', ISNULL(CONVERT(varchar(5), e.DMNED_NOMBRE_EXEMPLAIRE), '-')), ' ')
                    WITHIN GROUP (ORDER BY e.DMNED_ID_DMNED)
    FROM v2.DEMANDE_EDITION e CROSS JOIN rcs.DemandeLiee m WHERE m.NumeroDemande = @m AND e.DMNED_REFERENCE_DESTINATAIRE IN (@i, @d)
    """, ("@m", ids5.ElementAtOrDefault(1) ?? ""), ("@i", numImmat), ("@d", numDas));
Exiger(editions == $"LOT2_ATTES_PROV:mere:{numImmat}:Arrivée:DEMANDE:C:-:1 LOT2_ARRIVEE_1_IMP:mere:{numImmat}:Arrivée:DEMANDE:C:ARRIVEE:2 LOT2_ARRIVEE_1_IMP:mere:{numDas}:Arrivée:DEMANDE:C:ARRIVEE:2",
    $"TRA-004 CA06 : l'attestation (cochee) et un bordereau de numerisation par demande numerisee, sur la demande d'arrivee, destinataire = la demande saisie, ARRIVEE_NB_EX_BDXNUM exemplaires ({editions})");
Exiger(r5 is { Editions.Length: 3 } && r5.Editions[0].Document == "Attestation provisoire de dépôt" && r5.Editions[0].Destinataire == "SCI DU PARC",
    "TRA-004 CA06 : le resultat du geste montre les trois editions mises dans la file (tableau des editions de l'ecran)");
await Sql("DELETE FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'LOT2_ATTES_PROV'");
var (c6, r6, _) = await Pli(new PliArrivee(null, null, [Demande("CERTIREG", "SANS PARAMETRE", attestation: true)]));
Exiger(c6 == HttpStatusCode.OK && r6 is { Fait: true, Avertissement: true, Editions.Length: 0 } && r6.Message.Contains("Aucun paramètre d'édition LOT2_ATTES_PROV", StringComparison.Ordinal),
    $"TRA-004 CA06 jumeau : sans paramètre d'édition, RIG v2 ne pose pas l'attestation ; la V3 non plus, et le dit (« {r6?.Message} »)");

// ---- Le pont de l'ecran (ce que l'agent fait a l'ecran) contre ce serveur, et sans serveur.
Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur client;
try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
var choix = await EcranArrivee.ChoixAsync(client, Greffe);
Exiger(choix is { Mode: "serveur" } && choix.Types.Select(t => t.Reference).OrderBy(x => x).SequenceEqual(["A1_C", "CERTIREG", "DAS", "DCA", "IMMAT"])
       && choix.Types.Where(t => t.Numerisation).Select(t => t.Reference).OrderBy(x => x).SequenceEqual(["A1_C", "DAS", "IMMAT"])
       && choix.Agents.Select(a => a.IdV2).OrderBy(x => x).SequenceEqual([101, 102, 104]),
    $"TRA-004 CA08 : la saisie propose les types saisis a l'arrivee avec un abrege (ni ARRIVEE ni MASQUE), la numerisation ouverte a IMMAT, A1_C, DAS, et les agents actifs ({string.Join(",", choix.Types.Select(t => t.Reference))})");
var parPont = await EcranArrivee.EnregistrerPliAsync(client, Greffe, new PliVue("PTT", jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    [new DemandePliVue("DCA", "BOULANGERIE DU PONT", "2020B00030", false, "", true)]));
var relu = await EcranArrivee.TrouverAsync(client, Greffe, new CriteresArrivee(parPont.Ids.FirstOrDefault() ?? "?", "", "", "", "", null, null, false, false, 50));
Exiger(parPont is { Fait: true, Ids.Length: 3 } && relu is { Mode: "serveur", Lignes: [var lPont] } && lPont.NumDemande == parPont.Ids[2]
       && lPont.TypeDemande == "DCA depot des comptes annuels" && lPont.Attestation is false,
    $"TRA-004 CA08 : un pli enregistre par le pont de l'ecran cree sa demande, relue par la liste : n°{relu.Lignes.FirstOrDefault()?.Numero}, demande {relu.Lignes.FirstOrDefault()?.NumDemande} (« {parPont.Message} »)");
Exiger(await EcranArrivee.EnregistrerPliAsync(null, null, new PliVue("", "", [])) is { Fait: false, SansEcrivain: true }
       && (await EcranArrivee.ChoixAsync(null, null)).Mode == "demo",
    "TRA-004 CA08 jumeau : sans serveur, le pont ne fait rien et dit « Démonstration »");
Exiger((await EcranArrivee.EnregistrerPliAsync(client, Greffe, new PliVue("PTT", "18/12/2026", [new DemandePliVue("DCA", "X", "", false, "", false)]))) is { Fait: false } d
       && d.Message.Contains("n'est pas une date", StringComparison.Ordinal),
    "TRA-004 CA08 : une date illisible est refusee par le pont, rien n'est envoye");

// ============================================================ 2. TRA-005 — RECHERCHER UNE ARRIVEE, EDITER LE REGISTRE

var crit = new CriteresArrivee("", "", "", "", "", null, null, false, false, 50);
await Sql("INSERT INTO v2.ARRIVEE (ARRV_NUM_ARRIVEE, ARRV_MODE_ARRIVEE, ARRV_DATEHEURE, ARRV_PAIEMENT_JOINT, ARRV_CASE_COURRIER) VALUES ('A2600100001', 'PTT', '20260101 09:00', 1, 'C-01')");
var toutes = await EcranArrivee.TrouverAsync(client, Greffe, crit);
var totalArrivees = int.Parse(await Val("SELECT COUNT(*) FROM v2.ARRIVEE"), CultureInfo.InvariantCulture);
Exiger(toutes is { Mode: "serveur" } && toutes.Total == totalArrivees && toutes.Lignes.First().Numero == parPont.Ids[0] && toutes.Lignes.Last().Numero == "A2600100001",
    $"TRA-005 CA01 : la recherche sans filtre rend toutes les arrivees ({toutes.Total}/{totalArrivees}), la plus recente en tete");
var parDemande = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritNumArrivee = numeroFille });
Exiger(parDemande.Lignes is [var lf] && lf.Numero == numeroPli && lf.NumDemande == numeroFille,
    $"TRA-005 CA01 : chercher le numero d'une demande saisie trouve son pli ({parDemande.Lignes.Length} ligne(s))");
// Un pli porte deux arrivees, comme dans RIG v2 (A2616200061 et A2616200060, celle de sa demande d'arrivee) : la liste les montre
// toutes deux, le pli avec sa premiere demande saisie, l'autre avec la demande d'arrivee.
var parPeriode = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritDu = hier, CritAu = hier });
Exiger(parPeriode.Lignes.Length == 2 && parPeriode.Lignes[0].Numero == ids2[0] && parPeriode.Lignes[0].NumDemande == ids2[2]
       && parPeriode.Lignes[1].NumDemande == ids2[1],
    $"TRA-005 CA01 : la periode du..au (jours entiers) ne rend que le pli date de ce jour-la et l'arrivee de sa demande d'arrivee ({string.Join(", ", parPeriode.Lignes.Select(l => $"{l.Numero}:{l.NumDemande}"))})");
var parMode = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritMode = "ACC" });
Exiger(parMode.Lignes.All(l => l.ModeLisible == "Accueil") && parMode.Lignes.Length == 2,
    $"TRA-005 CA01 : le mode ACC ne rend que les arrivees « Accueil » ({parMode.Lignes.Length})");
var plafond = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritTopMax = 2 });
Exiger(plafond.Lignes.Length == 2 && plafond.Total == totalArrivees,
    "TRA-005 CA01 jumeau : « Nombre maxi. » coupe l'affichage, pas le total");
var aNumeriser = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritNonNumerise = true });
Exiger(aNumeriser.Lignes.Select(l => l.Numero).OrderBy(x => x).SequenceEqual(new[] { ids5[0], rJ!.Ids[0] }.OrderBy(x => x)) && aNumeriser.Lignes.All(l => !l.Numerise),
    $"TRA-005 CA02 : « Reste a numeriser » ne rend que les plis dont une demande attend l'archivage ({aNumeriser.Lignes.Length})");
var avecPaiement = await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritPaiement = true });
Exiger(avecPaiement.Lignes is [var lp] && lp.Numero == "A2600100001",
    "TRA-005 CA02 : « Paiement joint » ne rend que l'arrivee avec paiement");
var attestee = (await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritNumArrivee = ids5[0] })).Lignes.Single();
Exiger(attestee.Attestation && attestee.NumDemande == numImmat && attestee.Utilisateur == "MARTIN Paul" && attestee.TypeDemande == "immatriculations R,C,S,",
    $"TRA-005 CA02 : un pli montre sa premiere demande saisie, son type, son utilisateur designe et son attestation ({attestee.NumDemande}, {attestee.Utilisateur})");

// ---- Le registre des arrivees : le moteur commun des documents, un PDF relu.
var avantRegistre = await Empreinte();
var registre = await EcranArrivee.RegistreAsync(client, Greffe, crit with { CritDu = jour.AddDays(-30), CritAu = jour });
var idRegistre = registre.Editions.FirstOrDefault()?.IdEdition ?? 0;
Exiger(registre is { Fait: true, Editions: [{ Produite: true, Document: "Registre des arrivées" }] }
       && await Val("SELECT CONCAT(DMNED_PHASE_TRAITEMENT, '|', DMNED_CODE_MAQUETTE, '|', CASE WHEN DMNED_NUM_DOCUMENT_EDITION IS NULL THEN 'sans' ELSE 'doc' END, '|', ISNULL(CONVERT(varchar, DMNED_ID_DMND), 'sans-demande')) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @i", ("@i", idRegistre))
          == "E|RIGV3_REGISTRE_ARRIVEES|doc|sans-demande",
    $"TRA-005 CA03 : « Éditer le registre » pose l'édition et le moteur commun la produit : document dans la GED, édition émise (E), sans demande (« {registre.Message} »)");
Exiger(await Val("SELECT COUNT(*) FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = 'RIGV3_REGISTRE_ARRIVEES'") == "1"
       && await Val("SELECT COUNT(*) FROM soc.Journal WHERE Objet IN (N'la maquette « Registre des arrivées »', N'l''édition « Registre des arrivées »') AND Verbe = 'a cree'") == "2"
       && await Val("SELECT COUNT(*) FROM soc.Journal WHERE Objet LIKE N'l''édition « Registre des arrivées » pour %' AND Verbe = 'a modifie'") == "1",
    "TRA-005 CA03 : la maquette du registre est deposee dans la base du greffe, et le geste va au journal (maquette, edition, production)");
var ouvert = await EcranGenere.OuvrirEditionAsync(client, Greffe, idRegistre, _ => { });
string textePdf = "";
var pages = 0;
if (ouvert is { Mode: "pdf", Document: { Pages: [var page] } })
{
    using var pdf = PdfDocument.Open(page);
    pages = pdf.NumberOfPages;
    textePdf = string.Join("\n", pdf.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
}
var dansLOrdre = toutes.Lignes.Where(l => l.Instant() >= jour.AddDays(-30)).Select(l => textePdf.IndexOf(l.Numero, StringComparison.Ordinal)).ToList();
Exiger(pages >= 1 && textePdf.Contains("Registre des arrivées", StringComparison.Ordinal) && textePdf.Contains("Greffe du Tribunal de Commerce", StringComparison.Ordinal)
       && textePdf.Contains($"du {jour.AddDays(-30):dd/MM/yyyy} au {jour:dd/MM/yyyy}", StringComparison.Ordinal)
       && dansLOrdre.All(i => i >= 0) && dansLOrdre.SequenceEqual(dansLOrdre.Order()) && textePdf.Contains(numeroFille, StringComparison.Ordinal)
       && textePdf.Contains("BOULANGERIE DU PONT", StringComparison.Ordinal) && textePdf.Contains("SCI DU PARC", StringComparison.Ordinal)
       && !textePdf.Contains("A2600100001", StringComparison.Ordinal) && !textePdf.Contains("MERGEFIELD", StringComparison.Ordinal) && !textePdf.Contains("«", StringComparison.Ordinal),
    $"TRA-005 CA03 : le registre s'ouvre en PDF par le pont (« Visualiser ») et se relit : titre, greffe, periode, chaque arrivee de la periode dans l'ordre de la liste, ses demandes et leur nom, aucun champ non fusionne ({pages} page(s), {dansLOrdre.Count} arrivees ; ouverture : {ouvert.Mode} {ouvert.Message})");
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "registre-des-arrivees.pdf"), ouvert.Document is { Pages: [var p0] } ? p0 : []);
var second = await EcranArrivee.RegistreAsync(client, Greffe, crit with { CritPaiement = true });
Exiger(second is { Fait: true } && await Val("SELECT COUNT(*) FROM v2.MAQUETTE") == "1" && await Val("SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'RIGV3_REGISTRE_ARRIVEES'") == "2",
    "TRA-005 CA03 jumeau : un second registre reprend la maquette deja deposee (une seule ligne MAQUETTE) et pose sa propre edition");

// ---- Les refus du registre (TRA-005 CA04).
var avantRefus = await Empreinte();
var rien = await EcranArrivee.RegistreAsync(client, Greffe, crit with { CritNumArrivee = "INTROUVABLE" });
Exiger(rien is { Fait: false } && rien.Message == "Aucune arrivée ne répond à ces filtres : aucun registre n'est produit." && await Empreinte() == avantRefus,
    $"TRA-005 CA04 : sans arrivee trouvee, aucun registre vide n'est produit, rien d'ecrit (« {rien.Message} »)");
var (cLim, rLim, brutLim) = await Poster<ResultatGeste>(RoutesArrivees.Registre, new RechercheArrivees(null, null, null, null, null, null, null, false, false, 50), Limite);
Exiger(cLim == HttpStatusCode.Forbidden && brutLim.Contains("Vous n'êtes pas autorisé à exécuter le processus 'ARRIVEE'.", StringComparison.Ordinal) && await Empreinte() == avantRefus,
    $"TRA-005 CA04 : sans la fonction ARRIVEE, le registre est refuse (403), rien d'ecrit ({cLim})");
var (cAgent, rAgent, _) = await Poster<ResultatGeste>(RoutesArrivees.Registre, new RechercheArrivees(null, null, null, null, null, null, null, false, false, 50));
Exiger(cAgent == HttpStatusCode.OK && rAgent is { Fait: true },
    "TRA-005 CA04 jumeau : la meme demande par un agent qui a la fonction produit le registre");
Exiger(await EcranArrivee.RegistreAsync(null, null, crit) is { Fait: false, SansEcrivain: true },
    "TRA-005 CA04 jumeau : sans serveur, le pont ne produit rien et dit « Démonstration »");

// ---- TRA-005 CA06 (lot 48 du plan-78e3a1ea) : UNE ARRIVEE OUVRE SA DEMANDE. Le juge du plan a vu, serveur branche, le clic sur une arrivee
// afficher « Dossier introuvable -- Aucun dossier RCS... ne porte le numero D2635600005 » : le n° de la DEMANDE partait vers l'ouverture d'un
// dossier (OuvrirParNumero, Pont/DossierDuGreffe.cs VientDuGreffe). La page joue ici le geste que l'ecran remonte au clic (« ouvrirDemande » ;
// web/src/ecrans/EcranArrivee.test.tsx le tient a l'ecran) sur la ligne que le pont de l'ecran a lue dans la base : l'ecran Demandes s'ouvre
// sur ELLE, sans dossier, et sa fiche se lit par la route du lot 2 (TRA-001), celle du panneau qui la montre. Contre-epreuve : OuvrirDemande
// rendu a OuvrirParNumero (l'ancien ouvrir), ce controle rougit.
var etatAvantPage = Environment.GetEnvironmentVariable("RIGV3_ETAT");
var etatPage = Path.Combine(Path.GetTempPath(), "rigv3-arrivees-" + Guid.NewGuid().ToString("N") + ".json");
Environment.SetEnvironmentVariable("RIGV3_ETAT", etatPage);
try
{
    var ligneDuPli = (await EcranArrivee.TrouverAsync(client, Greffe, crit with { CritNumArrivee = numeroFille })).Lignes.Single();
    await using var pageDemande = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
    pageDemande.Initialiser();
    pageDemande.Agir("ouvrirDemande", JsonSerializer.SerializeToElement(ligneDuPli.NumDemande));
    var ouverte = pageDemande.Vue();
    Exiger(ouverte.Proc is { Code: "PROC_DEMANDE" } p && p.Ecran.Ouverture?.Id == numeroFille && ouverte.Dossier is null,
        $"TRA-005 CA06 : le clic sur l'arrivee {ligneDuPli.Numero} ouvre l'ecran Demandes sur SA demande {ligneDuPli.NumDemande}, aucun dossier " +
        $"(ecran {ouverte.Proc?.Code} sur « {ouverte.Proc?.Ecran.Ouverture?.Id} », dossier « {ouverte.Dossier?.Numero} » {ouverte.Dossier?.Avis?.Titre})");
    var fiche = await EcranDemandes.LireTraitementAsync<DemandeVisee, FicheDemande>(client, Greffe, "la demande", RoutesSocleDemandes.Fiche,
                                                                                    new DemandeVisee(ligneDuPli.NumDemande));
    var liste = await EcranDemandes.TrouverAsync(client, Greffe, new CriteresDemandes(ligneDuPli.NumDemande, "", "", null, null, [], false, false, 50), []);
    Exiger(fiche is { Mode: "serveur", Valeur: { } f } && f.Numero == numeroFille && f.Dossier == "2020B00030" && f.Nom == "LA CREPE'RIT (02/06/2026)"
           && liste.Lignes.Select(l => l.Numero).SequenceEqual([numeroFille]),
        $"TRA-005 CA06 : l'ecran ouvert la trouve par son critere « Demande » et lit sa fiche par la route du lot 2 (TRA-001) : " +
        $"{fiche.Valeur?.Numero} « {fiche.Valeur?.Nom} », dossier {fiche.Valeur?.Dossier} ({fiche.Mode} {fiche.Message} ; liste {string.Join(",", liste.Lignes.Select(l => l.Numero))})");
    pageDemande.Agir("ouvrirCode", JsonSerializer.SerializeToElement("PROC_DEMANDE"));
    Exiger(pageDemande.Vue().Proc is { Code: "PROC_DEMANDE", Ecran.Ouverture: null },
        "TRA-005 CA06 : rouvert par le menu, l'ecran Demandes redevient la liste entiere");

    // Jumeaux : sans serveur, l'arrivee de la demonstration ouvre comme avant le dossier de sa demande ; sans numero de demande, rien.
    await using var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, null) };
    sans.Initialiser();
    var avant = sans.Vue();
    sans.Agir("ouvrirDemande", JsonSerializer.SerializeToElement(""));
    var sansNumero = sans.Vue();
    sans.Agir("ouvrirDemande", JsonSerializer.SerializeToElement("004176"));
    var demo = sans.Vue();
    Exiger(sansNumero.Proc?.Code == avant.Proc?.Code && sansNumero.Proc?.Ecran.Ouverture == avant.Proc?.Ecran.Ouverture
           && sansNumero.Dossier?.Numero == avant.Dossier?.Numero && demo.Proc is null && demo.Dossier?.Numero == "004176",
        $"TRA-005 CA06 jumeau : sans serveur, l'arrivee ouvre comme avant le dossier de la demonstration ({demo.Proc?.Code} {demo.Dossier?.Numero}) ; " +
        $"sans demande, rien ne change ({avant.Proc?.Code}/{avant.Dossier?.Numero} -> {sansNumero.Proc?.Code}/{sansNumero.Dossier?.Numero})");
}
finally
{
    Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvantPage);
    try { File.Delete(etatPage); } catch (IOException) { }
}

// ============================================================ 3. SED-015 CA05 — LE PLI ARRIVE A L'HEURE DU GREFFE, PAS A CELLE DU SERVEUR

// Le greffe passe au fuseau de Mayotte (UTC+3) et l'horloge du serveur a 21:30 UTC (22:30 a Paris) : a Mayotte, il est deja 00:30 le
// lendemain. La route lit l'heure du greffe (HorlogeGreffe.MaintenantAsync) ; une route qui relirait l'horloge du serveur (DateTime.Now)
// ecrirait l'heure de la machine du banc, et ce controle tomberait.
await Sql(HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauMayotte), ("@c", Greffe));
horloge.Fixe = HorlogeBanc.SoireeUtc;
var (cMay, rMay, brutMay) = await Pli(new PliArrivee(null, null, [Demande("IMMAT", "SED-015 MAYOTTE")]));
horloge.Fixe = null;
var datesMayotte = await Val("""
    SELECT CONCAT(CONVERT(varchar(16), a.ARRV_DATEHEURE, 120), '|', CONVERT(varchar(16), m.CreeLe, 120), '|',
                  CONVERT(varchar(16), f.CreeLe, 120))
    FROM v2.ARRIVEE AS a, rcs.DemandeLiee AS m, rcs.DemandeLiee AS f
    WHERE a.ARRV_NUM_ARRIVEE = @a AND m.NumeroDemande = @m AND f.NumeroDemande = @f
    """, ("@a", rMay?.Ids.ElementAtOrDefault(0) ?? ""), ("@m", rMay?.Ids.ElementAtOrDefault(1) ?? ""), ("@f", rMay?.Ids.ElementAtOrDefault(2) ?? ""));
var lendemain = string.Join("|", Enumerable.Repeat(HorlogeBanc.LendemainMayotte, 3));
Exiger(cMay == HttpStatusCode.OK && datesMayotte == lendemain,
    $"SED-015 CA05 : a 21:30 UTC, le pli enregistre pour un greffe de Mayotte (UTC+3), sa demande d'arrivee et sa demande sont dates du LENDEMAIN " +
    $"00:30, l'heure du greffe -- ni celle du serveur, ni UTC (attendu {lendemain}, lu {datesMayotte} ; {cMay} « {rMay?.Message ?? brutMay} »)");
await Sql(HorlogeBanc.PoserFuseau, ("@f", HorlogeBanc.FuseauParis), ("@c", Greffe));

// ============================================================ 4. LA RECHERCHE PAR NUMERO, SUR UN REGISTRE DE LA TAILLE DE CELUI D'UN GREFFE

// Lot 19 du plan-ed72ac5b, 26/12/2026 : ecrite « numero du pli OU EXISTS (numero de la demande) », la recherche relisait l'index des numeros de demande a CHAQUE arrivee
// et expirait sur la copie de RIG_DEV (14 678 plis). Ici 14 000 plis : la requete revient en une fraction de seconde, ou depasse les 30 s de la connexion.
await Sql("""
    SET IDENTITY_INSERT v2.ARRIVEE ON;
    INSERT INTO v2.ARRIVEE (ARRV_ID_ARRV, ARRV_NUM_ARRIVEE, ARRV_DATEHEURE, ARRV_MODE_ARRIVEE, ARRV_CASE_COURRIER, ARRV_PAIEMENT_JOINT)
    SELECT 5000000 + n.value, CONCAT('A25001', RIGHT(CONCAT('0000', n.value), 5)), DATEADD(minute, n.value, '20250101'), 'PTT', 'A', 0 FROM GENERATE_SERIES(1, 14000) AS n;
    SET IDENTITY_INSERT v2.ARRIVEE OFF;
    INSERT INTO rcs.Demande (NumeroDemande, Etat, CodeFonction, IdArrivee) SELECT CONCAT('D25001', RIGHT(CONCAT('0000', n.value), 5)), N'V', N'DCA', 5000000 + n.value FROM GENERATE_SERIES(1, 14000) AS n;
    UPDATE STATISTICS v2.ARRIVEE; UPDATE STATISTICS rcs.Demande;
    """);
foreach (var (cherche, quoi) in new[] { ("A2500107777", "le numero du pli"), ("D2500107777", "le numero de sa demande") })
{
    var montre = System.Diagnostics.Stopwatch.StartNew();
    var (cNum, _, brutNum) = await Poster<object>(RoutesEcransMain.Arrivees, new RechercheArrivees(cherche, null, null, null, null, null, null, false, false, 50));
    Exiger(cNum == HttpStatusCode.OK && montre.Elapsed < TimeSpan.FromSeconds(10) && brutNum.Contains("A2500107777", StringComparison.Ordinal) && !brutNum.Contains("A2500107778", StringComparison.Ordinal),
        $"TRA-005 CA01 : parmi 14 000 plis, {quoi} ({cherche}) retrouve le pli, et lui seul, en {montre.ElapsedMilliseconds} ms ({cNum})");
}

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "Banc TransverseArrivees : tout est vert." : $"Banc TransverseArrivees : {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;

static class Extensions
{
    /// <summary>Le jour d'une ligne de la liste (horodatage « jj/mm/aaaa hh:mm »).</summary>
    public static DateOnly Instant(this LigneArrivee l)
        => DateOnly.ParseExact(l.Horodatage[..10], "dd/MM/yyyy", CultureInfo.InvariantCulture);
}
