using System.IO;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc des ECRANS FAITS MAIN BRANCHES SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 17, 26/11/2026).
// Jusqu'au lot 17, Demandes, Arrivee du courrier, Teletransmissions, BODACC et Ouvrir un dossier montraient JeuDemo meme
// branches au serveur de dev. Ce que la compilation ne dit pas, et que ce banc verifie sur des bases jetables :
//   1. les LECTURES (Serveur/Socle/EcransMain/) sur des lignes controlees : les filtres de RIG v2 cites dans chaque
//      fichier, chaque refus avec son jumeau accepte (meme borne, autre cote), l'ordre, le plafond et le total ;
//   2. les ROUTES par le vrai serveur en memoire : agent admis dans le greffe, 401 / 404 / 503 sans repli ;
//   3. les PONTS des cinq ecrans contre ce serveur (mode « serveur », lignes de la base, aucune de JeuDemo), sans serveur
//      (mode « demo » : JeuDemo, que l'ecran marque « exemple »), sans greffe et en panne (le motif, AUCUNE ligne) ; et le
//      geste « Ouvrir un dossier » branche : refuse, rien d'ecrit ;
//   4. (lot 5) « Dépôts judiciaires » : sa lecture, sa route et son pont, sur la meme marche ;
//   5. (lot 7) « Créer une audience » et « Gestion des audiences » : leurs lectures, routes et ponts, sur la meme marche.
//   6. (lot 6) « Consultation judiciaire », « Actes », « Recherche d'affaires » et « Réquisitions », de meme.
// fix-ok: pas un correctif -- le lot 6 du plan-676a4b19 ajoute une section par ecran branche (6 a 9), une edition par ecran ;
//   chaque section est prouvee par un defaut reinjecte (plancher 2014 des actes retire : 3 echecs, 26/11/2026).
//   Cause mesuree de l'edition suivante (section 9) : le pont posait NbInscriptions = 0 et ProcedureCollective = false en dur
//   (EcranRequisitionsBase.cs:75, objection du controle final) ; la lecture les tire maintenant des regles de la V2. Et la
//   section 6 lit le XML : RPJCE_FLUX est une colonne de DEMAT_RPJC_ENR (DEMAT_RPJC_ENR.sql:15), l'ecran le disait non relu.
// Identifiants des jeux : a partir de 2 700 000 ((10 + 17) x 100 000, regle du plan). Il lui faut le SQL Server de
// developpement : « docker compose up -d » a la racine du depot.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
var jour = DateTime.Today;

// « EcransMainBaseCheck.exe alertes-copie [agent] » : les comptes de l'accueil face aux requetes de RIG v2, sur la copie de RIG_DEV (Alertes.cs).
if (args is ["dossier-copie", ..]) return await BancDossier.ComparerCopieAsync(args[1..]);   // la page d'un dossier face a RIG v2 (Dossier.cs)
if (args is ["informations-copie", ..]) return await BancInformations.ComparerCopieAsync(args[1..]);   // sa fiche, champ par champ (InformationsDossierCopie.cs)
if (args is ["informations-tables"]) return await BancInformations.EcrireTablesAsync();
if (args is ["kbis-v2", ..]) return await ComparaisonExtraitKbis.JouerAsync(racine, args[1..]);   // l'extrait Kbis face a celui que RIG v2 garde (ExtraitKbisV2.cs)
if (args is ["pieces-copie", ..]) return await BancPieces.ComparerCopieAsync(args[1..]);     // ses pieces, de meme (PiecesDossier.cs)
if (args is ["alertes-copie", ..]) return await BancAlertes.ComparerCopieAsync(racine, args.ElementAtOrDefault(1) ?? "arthur.lepley");
if (args is ["judiciaire-copie", ..]) return await BancJudiciaire.ComparerCopieAsync(args[1..]);   // PC, instance, inscription, et les tâches des agents (DossierJudiciaire.cs)
if (args is ["volume", ..]) return await BancVolume.JouerAsync(racine, args[1..]);   // l'accueil et la page du dossier au volume de RIG_DEV, sans puis avec leurs index (VolumeLectures.cs)

// TOUT le banc est dans ce try, bases jetables comprises (leur suppression, a la sortie du bloc, peut lever) : aucune exception ne
// sort de Main. Le catch, a la fin du fichier, dit pourquoi. Le corps n'est pas decale d'un cran : 1 850 lignes reindentees
// noieraient l'historique du banc.
try
{
// ============================================================ 0. LES BASES, LE GREFFE, LES AGENTS

await using var commune = await BaseJetable.CreerAsync("EcrMainCommune");
await using var greffe = await BaseJetable.CreerAsync("EcrMainGreffe");
await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
const string Greffe = "9217", GreffeMuet = "9218", GreffeAbsent = "9299", Agent = "banc.main";

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
Task Sql(string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(greffe.Connexion, sql, () => Executer(greffe.Connexion, sql, p));
async Task<int> Compter(string sql)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    return Convert.ToInt32(await cmd.ExecuteScalarAsync());
}

await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'MAIN', N'Ecrans faits main');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc EcransMainBase');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT 2700001, @a, 'BANC', 'Main', 'BANCMAIN', 'M.', @g, Id, 0 FROM soc.Service;
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT 2700002, 'banc.dupont', 'DUPONT', 'Marie', 'MDUPONT', 'Mme', @g, Id, 0 FROM soc.Service;
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE CompteWindows = @a;
    """, ("@g", Greffe), ("@a", Agent));
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
foreach (var (code, nomBase) in new[] { (Greffe, greffe.Nom), (GreffeMuet, $"{BaseJetable.Prefixe}inexistante_{Guid.NewGuid():N}") })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));

// Les tables V2 lues : les colonnes lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le
// 26/11/2026). DOSSIER_RCS, ENTREPRISE, CLIENT, UTILISATEUR et PROCESSUS_ET_FONCTIONALITE sont les fiches des migrations
// (rec.DossierRcs, rcs.Identite, rec.Client, soc.Compte, soc.Fonction : Serveur/Recopie/FichesV3.cs, ReprisesPhase1.cs).
await Sql("""
    CREATE TABLE v2.ETAT_DEMANDE (R_ETATDEMAND_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_ETATDEMAND_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_DSRCS int NULL, DMND_ID_UTLST int NULL, DMND_ID_ARRV int NULL,
        DMND_ID_DMND_MERE int NULL, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL, DMND_NUM_INDICATIF varchar(14) NULL,
        DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_LIBELLE_ECRAN varchar(35) NULL,
        DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL);
    CREATE TABLE v2.EDI_DOSSIER (EDIDO_ID_EDIDO int NOT NULL PRIMARY KEY, EDIDO_ID_DMND int NULL);
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NULL, FACTU_ID_CLIEN int NULL,
        FACTU_DATE_CREATION datetime NULL);
    CREATE TABLE v2.MODE_ARRIVEE (R_MODEARRIVE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_MODEARRIVE_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NULL,
        ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NULL,
        ARRV_CASE_COURRIER varchar(10) NULL);
    CREATE TABLE v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF int NOT NULL PRIMARY KEY, DMTLCF_ID_DMND int NULL, DMTLCF_ARCHIVAGE_ETAT varchar(2) NULL);
    CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_ARCHIVAGE_ETAT varchar(2) NULL);
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_VALEUR_ID_SOURCE varchar(40) NULL, DMNED_CODE_MAQUETTE varchar(40) NULL);
    CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_DSRCS int NULL, PRCLL_NUM_PC varchar(10) NULL);
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_ID_DSRCS int NULL, PREVE_NUM_PRV varchar(10) NOT NULL);
    CREATE TABLE v2.ETABLISSEMENT_PC (ETBPC_ID_ETBPC int NOT NULL PRIMARY KEY, ETBPC_ID_PRCLL int NULL, ETBPC_ID_PREVE int NULL, ETBPC_NUM_ORDRE smallint NULL);
    CREATE TABLE v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR int NOT NULL PRIMARY KEY, EVNPR_ID_PRCLL int NULL, EVNPR_ID_PREVE int NULL,
        EVNPR_CODE_EVE_PRO varchar(10) NOT NULL, EVNPR_DATE datetime NULL);
    CREATE TABLE v2.BORDEREAU (BRDRC_ID_BRDRC int NOT NULL PRIMARY KEY, BRDRC_DATE_TRANSMISSION varchar(24) NULL,
        BRDRC_TYPE_BODACC varchar(5), BRDRC_ETAT_XML varchar(2), BRDRC_ID_TRANSMISSION_XML int);
    CREATE TABLE v2.BODACC (BDCCR_ID_BDCRC int NOT NULL PRIMARY KEY, BDCCR_ID_EVNPR int NULL, BDCCR_ID_BRDRC int NULL, BDCCR_ETAT_BODACC varchar(2) NULL,
        BDCCR_NUMERO_ANNONCE int NULL, BDCCR_TYPE_ANNONCE varchar(1) NULL, BDCCR_DATE_ENVOI datetime NULL, BDCCR_NUM_BORDEREAU varchar(10) NULL,
        BDCCR_NUM_PARUTION varchar(8) NULL, BDCCR_DATE_PUBLICITE datetime NULL, BDCCR_NUM_FACTURE varchar(9) NULL, BDCCR_TEXTE_BODACC varchar(max) NULL);
    """);

// Deux dossiers et leurs entreprises ; deux clients ; les traitements (fiche soc.Fonction : une procedure DLL, EXE ou
// PROCVB6 est un traitement ; une fonction FONC / FONCVB6 non, OPE_SEARCH_BLOC_2.cs:47-55) ; les etats de RIG v2.
async Task Dossier(int id, string nom, string siren, string gestion, DateTime immat, string forme)
    => await Sql("""
        SET IDENTITY_INSERT rcs.Personne ON;
        INSERT INTO ref.FormeJuridique (Code) SELECT @forme WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = @forme);
        INSERT INTO rcs.Personne (Id, Nature) VALUES (@id, 'Morale');
        SET IDENTITY_INSERT rcs.Personne OFF;
        SET IDENTITY_INSERT rcs.Identite ON;
        INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES (@id, @id, @siren, NULL, @nom, @forme);
        SET IDENTITY_INSERT rcs.Identite OFF;
        SET IDENTITY_INSERT rcs.Dossier ON;
        INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
        VALUES (@id, @id, 'B1', @gestion, @siren, @immat, 'C', 0, @immat, '1', 0, 0, 0, 0, 0);
        SET IDENTITY_INSERT rcs.Dossier OFF;
        """, ("@id", id), ("@nom", nom), ("@siren", siren), ("@gestion", gestion), ("@immat", immat), ("@forme", forme));
await Dossier(2700001, "ALPHA BASE SARL", "412700001", "2019B27001", new DateTime(2019, 3, 12), "RL");
await Dossier(2700002, "BETA BASE SAS", "412700002", "2021B27002", new DateTime(2021, 6, 1), "ZZ");
await Sql("""
    SET IDENTITY_INSERT rec.Client ON;
    INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, EstComptePc, EstCompteWeb)
    VALUES (2700001, 'CALPHA', '411270001', 'CABINET ALPHA', 'Jean', 'C', 'M.', 0, 0),
           (2700002, 'BCONS', '411270002', 'BETA CONSEIL', NULL, 'C', NULL, 0, 0);
    SET IDENTITY_INSERT rec.Client OFF;
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('DCA', 'Depot des comptes annuels', 'DLL'), ('IMMAT', 'Immatriculation', 'EXE'),
        ('ANCIEN', 'Procedure VB6', 'PROCVB6'), ('XFONC', 'Une fonction', 'FONC'), ('VBFONC', 'Une fonction VB6', 'FONCVB6');
    INSERT INTO v2.ETAT_DEMANDE VALUES ('Q', 'Qualifiée'), ('A', 'Arrivée'), ('I', 'Interrompue'), ('V', 'Validée'), ('N', 'Réclamation');
    INSERT INTO ref.FormeJuridique (Code) SELECT 'RL' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = 'RL');
    UPDATE ref.FormeJuridique SET Libelle = 'Société à responsabilité limitée', AbregeFrancais = 'SARL' WHERE Code = 'RL';
    """);

// ============================================================ 1a. DEMANDES (LectureDemandes.cs)

async Task Demande(int id, string nom, string? indicatif, string etat, bool enCours, string? code, int? dossier, int? agent,
                   DateTime? creee, DateTime? validee = null, int? arrivee = null, int? mere = null, string? libelle = null)
    => await Sql("INSERT INTO v2.DEMANDE VALUES (@id, @d, @u, @ar, @m, @n, @nom, @ind, @e, @ec, @c, @lib, @cr, @va);",
        ("@id", id), ("@d", dossier), ("@u", agent), ("@ar", arrivee), ("@m", mere), ("@n", id.ToString()), ("@nom", nom), ("@ind", indicatif),
        ("@e", etat), ("@ec", enCours), ("@c", code), ("@lib", libelle), ("@cr", creee), ("@va", validee));
await Demande(2700010, "Depot des comptes 2025 - ALPHA BASE", "2019B27001", "V", false, "DCA", 2700001, 2700002, jour.AddDays(-10).AddHours(9), jour.AddDays(-2));
await Demande(2700011, "Immatriculation - BETA BASE", "2021B27002", "Q", true, "IMMAT", 2700002, null, jour.AddDays(-1).AddHours(23));
await Demande(2700012, "Modification - GAMMA BASE", null, "A", false, "IMMAT", null, null, jour.AddDays(-3).AddHours(14));
await Demande(2700013, "Pieces manquantes - DELTA BASE", null, "Y", false, "DCA", null, null, jour.AddDays(-4));   // « En attente pieces »
await Demande(2700014, "Reclamation - EPSILON BASE", null, "N", false, "DCA", null, null, jour.AddDays(-5));
await Sql("""
    INSERT INTO v2.FACTURE VALUES ('F270001', '2700010', 2700001, @j9), ('F270002', '2700010', 2700002, @j2), ('F270003', '2700011', 2700001, @j1);
    INSERT INTO v2.EDI_DOSSIER VALUES (2700001, 2700011);
    """, ("@j9", jour.AddDays(-9)), ("@j2", jour.AddDays(-2)), ("@j1", jour.AddDays(-1)));

async Task<DemandesLues> Demandes(string? texte = null, string? client = null, string? processus = null, DateTime? du = null,
                                  DateTime? au = null, string[]? etats = null, bool enCours = false, int plafond = 50)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    return await LectureDemandes.LireAsync(cn, new RechercheDemandes(texte, client, processus,
        du is { } d ? DateOnly.FromDateTime(d) : null, au is { } a ? DateOnly.FromDateTime(a) : null, etats ?? [], enCours, plafond), CancellationToken.None);
}
string Numeros(IEnumerable<DemandeLue> l) => string.Join(",", l.Select(d => d.Numero));

var toutes = await Demandes();
Exiger(Numeros(toutes.Lignes) == "2700014,2700012,2700011,2700010" && toutes.Total == 4,
    $"demandes : la plus recente en tete (DMND_ID_DMND decroissant), « En attente pieces » (Y) jamais montree ({Numeros(toutes.Lignes)}, total {toutes.Total})");
var d10 = toutes.Lignes.Single(d => d.Numero == "2700010");
Exiger(d10 is { Siren: "412700001", Dossier: "2019B27001", Etat: "Validée", TraitementLibelle: "Depot des comptes annuels", Utilisateur: "DUPONT Marie",
                Client: "BETA CONSEIL (BCONS)", EnCours: false } && d10.Creation == jour.AddDays(-10).AddHours(9) && d10.Validation == jour.AddDays(-2),
    $"demande : Siren du dossier, libelle de l'etat et du traitement, agent « nom prenom », client de la DERNIERE facture « nom (abrege) » ({d10})");
var d11 = toutes.Lignes.Single(d => d.Numero == "2700011");
Exiger(d11 is { Client: "M. CABINET ALPHA Jean (CALPHA)", Utilisateur: "", EnCours: true }, $"client « civilite nom prenom (abrege) » (MetierProcDemande.cs:93-100), sans agent : vide ({d11.Client})");
Exiger(toutes.Lignes.Single(d => d.Numero == "2700012") is { Client: "", Siren: "", Dossier: "" }, "une demande sans facture ni dossier : client, Siren et dossier vides");
// RIG v2 lit ETAT_DEMANDE SANS tri (OPE_ETATS_DMD.cs:63) : l'ordre de la table, que SQL ne garantit pas. Le banc controle
// l'ensemble, et « Traitement EDI » apres (:70).
Exiger(toutes.Etats[..^1].Order().SequenceEqual(new[] { "Qualifiée", "Arrivée", "Interrompue", "Validée", "Réclamation" }.Order())
       && toutes.Etats[^1] == LectureDemandes.EtatTraitementEdi,
    $"etats proposes : ETAT_DEMANDE, puis « Traitement EDI » (OPE_ETATS_DMD.cs:63-70) ({string.Join(", ", toutes.Etats)})");
Exiger(toutes.Traitements.SequenceEqual(["ANCIEN", "DCA", "IMMAT"]) && toutes.LibellesTraitements.SequenceEqual(["Procedure VB6", "Depot des comptes annuels", "Immatriculation"]),
    $"traitements proposes : procedures DLL / EXE / PROCVB6, pas les fonctions FONC / FONCVB6 ni les fonctions neuves V3 ({string.Join(", ", toutes.Traitements)})");

Exiger(Numeros((await Demandes(processus: "DCA")).Lignes) == "2700014,2700010" && Numeros((await Demandes(processus: "IMMAT")).Lignes) == "2700012,2700011",
    "processus : DMND_CODE_PROSS egal (refus : l'autre code ; jumeau : le sien)");
Exiger(Numeros((await Demandes(etats: ["Validée"])).Lignes) == "2700010" && Numeros((await Demandes(etats: ["Qualifiée", "Réclamation"])).Lignes) == "2700014,2700011",
    "etats : les libelles coches, traduits en DMND_ETAT_DEMANDE IN (...)");
Exiger(Numeros((await Demandes(etats: [LectureDemandes.EtatTraitementEdi])).Lignes) == "2700011", "« Traitement EDI » : la demande qui a une ligne EDI_DOSSIER");
Exiger((await Demandes(etats: ["Inconnu"])).Lignes.Length == 0, "un libelle d'etat inconnu ne rend rien (jamais ignore en silence)");
Exiger(Numeros((await Demandes(enCours: true)).Lignes) == "2700011", "en cours uniquement : DMND_EN_COURS = 1");
Exiger(Numeros((await Demandes(du: jour.AddDays(-3))).Lignes) == "2700012",
    "« Du » seul = CE jour-la (MetierProcDemande.cs:671-679) : la demande de J-3 a 14 h, pas celle de J-1");
Exiger(Numeros((await Demandes(du: jour.AddDays(-3), au: jour.AddDays(-1))).Lignes) == "2700012,2700011",
    "« Du » et « Au » : la periode, la borne « Au » comprise jusqu'a 23 h (J-1 a 23 h)");
Exiger(Numeros((await Demandes(au: jour.AddDays(-5))).Lignes) == "2700014,2700010", "« Au » seul : jusqu'a ce jour compris");
Exiger(Numeros((await Demandes(client: "411270001")).Lignes) == "2700011,2700010" && (await Demandes(client: "411270009")).Lignes.Length == 0,
    "client en chiffres : le numero de compte de TOUTE facture de la demande (refus : un autre compte)");
Exiger(Numeros((await Demandes(client: "bco")).Lignes) == "2700010" && Numeros((await Demandes(client: "beta")).Lignes) == "2700010"
       && (await Demandes(client: "conseil")).Lignes.Length == 0,
    "client en lettres : le DEBUT du code abrege ou du nom (LIKE 'x%', :714-726) ; « conseil », au milieu du nom, ne trouve rien");
Exiger(Numeros((await Demandes(texte: "2700011")).Lignes) == "2700011" && Numeros((await Demandes(texte: "2019B27001")).Lignes) == "2700010"
       && Numeros((await Demandes(texte: "412 700 002")).Lignes) == "2700011" && Numeros((await Demandes(texte: "gamma")).Lignes) == "2700012"
       && (await Demandes(texte: "zzz")).Lignes.Length == 0,
    "demande : numero, numero de dossier, SIREN (espaces admis) ou mot du nom ; un texte absent ne trouve rien");
Exiger(Numeros((await Demandes(texte: "100%")).Lignes) == "" && Numeros((await Demandes(texte: "_")).Lignes) == "",
    "les caracteres speciaux du LIKE sont cherches tels quels (aucun nom ne contient « 100% » ni « _ »)");
var deux = await Demandes(plafond: 2);
Exiger(Numeros(deux.Lignes) == "2700014,2700012" && deux.Total == 4, $"plafond : les 2 premieres, le total reste 4 ({deux.Total})");

// ============================================================ 1b. ARRIVEES (LectureArrivees.cs)

await Sql("""
    INSERT INTO v2.MODE_ARRIVEE VALUES ('PTT', 'Poste'), ('EDI', 'Edi'), ('ACC', 'Accueil');
    INSERT INTO v2.ARRIVEE VALUES (2700101, 'A27000101', 'PTT', @j1, 'CABINET ALPHA', 'REF-ALPHA', 1, 'A'),
                                  (2700102, 'A27000102', 'EDI', @j2, 'INFOGREFFE', 'LIASSE-27', 0, ''),
                                  (2700103, 'A27000103', 'ACC', @j5, 'GUICHET BETA', NULL, 0, 'B');
    INSERT INTO v2.DEMAT_LIASSE_CFE VALUES (2700001, 2700111, '1');      -- en attente d'archivage : reste a numeriser
    INSERT INTO v2.DEMAT_DAS VALUES (2700001, 2700120, '2');             -- archive en GED : numerise
    INSERT INTO v2.DEMANDE_EDITION VALUES (2700001, '2700111', 'LOT2_ATTES_PROV'), (2700002, '2700120', 'LOT2_ARRIVEE_1_IMP');
    """, ("@j1", jour.AddDays(-1).AddHours(10)), ("@j2", jour.AddDays(-2).AddHours(9)), ("@j5", jour.AddDays(-5).AddHours(16)));
// L'arrivee postale : sa demande d'arrivee (la mere) et la demande saisie (la fille) ; l'arrivee EDI : sa seule demande.
await Demande(2700110, "Arrivee", null, "V", false, "ARRIVEE", null, null, jour.AddDays(-1), arrivee: 2700101);
await Demande(2700111, "Depot d'actes - ALPHA BASE", "2019B27001", "A", false, "DACT", 2700001, 2700002, jour.AddDays(-1), arrivee: 2700101, mere: 2700110, libelle: "Depot d'actes");
await Demande(2700120, "Modification - BETA BASE", "2021B27002", "Q", false, "MODIF", 2700002, null, jour.AddDays(-2), arrivee: 2700102, libelle: "Modification");

async Task<ArriveesLues> Arrivees(string? numero = null, string? nom = null, string? references = null, string? mode = null, string? caseCourrier = null,
                                  DateTime? du = null, DateTime? au = null, bool paiement = false, bool nonNumerise = false, int plafond = 50)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    return await LectureArrivees.LireAsync(cn, new RechercheArrivees(numero, nom, references, mode, caseCourrier,
        du is { } d ? DateOnly.FromDateTime(d) : null, au is { } a ? DateOnly.FromDateTime(a) : null, paiement, nonNumerise, plafond), CancellationToken.None);
}
string Arr(IEnumerable<ArriveeLue> l) => string.Join(",", l.Select(a => a.Numero));

var courrier = await Arrivees();
Exiger(Arr(courrier.Lignes) == "A27000101,A27000102,A27000103" && courrier.Total == 3 && courrier.ANumeriser == 1,
    $"arrivees : la plus recente en tete, total 3, une seule a numeriser ({Arr(courrier.Lignes)}, {courrier.ANumeriser})");
Exiger(courrier.Modes.Select(m => m.Code).SequenceEqual(["ACC", "EDI", "PTT"]) && courrier.Modes.First().Libelle == "Accueil",
    "les modes d'arrivee : MODE_ARRIVEE, par libelle");
var a101 = courrier.Lignes[0];
Exiger(a101 is { ModeLibelle: "Poste", NumDemande: "2700111", TypeDemande: "Depot d'actes", Utilisateur: "DUPONT Marie", Numerise: false, Attestation: true,
                 PaiementJoint: true, Case: "A", References: "REF-ALPHA" },
    $"arrivee postale : la demande SAISIE (la fille, pas la mere), son type et l'agent designe ; ligne demat en attente = a numeriser ; attestation LOT2_ATTES_PROV ({a101})");
Exiger(courrier.Lignes[1] is { NumDemande: "2700120", Numerise: true, Attestation: false, ModeLibelle: "Edi" },
    "arrivee EDI : sa demande ; demat archivee = numerisee ; un bordereau de numerisation n'est pas une attestation");
Exiger(courrier.Lignes[2] is { NumDemande: "", TypeDemande: "", Numerise: true, Attestation: false, References: "" }, "une arrivee sans demande : rien a numeriser, aucune demande");
Exiger(Arr((await Arrivees(mode: "EDI")).Lignes) == "A27000102" && Arr((await Arrivees(mode: "PTT")).Lignes) == "A27000101", "mode : ARRV_MODE_ARRIVEE egal");
Exiger(Arr((await Arrivees(nonNumerise: true)).Lignes) == "A27000101" && Arr((await Arrivees(paiement: true)).Lignes) == "A27000101",
    "reste a numeriser / paiement joint : la seule arrivee concernee");
Exiger(Arr((await Arrivees(numero: "A27000103")).Lignes) == "A27000103" && Arr((await Arrivees(numero: "2700120")).Lignes) == "A27000102",
    "numero : celui de l'arrivee, ou celui d'une de ses demandes");
Exiger(Arr((await Arrivees(nom: "beta")).Lignes) == "A27000103" && Arr((await Arrivees(references: "liasse")).Lignes) == "A27000102"
       && Arr((await Arrivees(caseCourrier: "B")).Lignes) == "A27000103" && (await Arrivees(nom: "gamma")).Lignes.Length == 0,
    "expediteur, references, case : contient (refus : un nom absent)");
Exiger(Arr((await Arrivees(du: jour.AddDays(-2))).Lignes) == "A27000101,A27000102" && Arr((await Arrivees(au: jour.AddDays(-2))).Lignes) == "A27000102,A27000103",
    "date d'arrivee du..au : jours entiers, bornes comprises (J-2 a 9 h est dans les deux)");

// ============================================================ 1c. BODACC (LectureBodacc.cs)

var debutAnnee = new DateTime(jour.Year, 1, 1);
await Sql("""
    INSERT INTO v2.PROCEDURE_COLLECTIVE VALUES (2700201, 2700001, 'P2700201'), (2700202, 2700001, 'P2700202'), (2700203, 2700001, NULL);
    INSERT INTO v2.ETABLISSEMENT_PC VALUES (2700001, 2700201, NULL, 1), (2700002, 2700202, NULL, 1), (2700003, 2700202, NULL, 2);
    INSERT INTO v2.PREVENTION VALUES (2700301, 2700002, 'V2700301');
    INSERT INTO v2.EVENEMENT_PROCEDURE VALUES (2700401, 2700201, NULL, 'OJRJ', @j20), (2700402, 2700202, NULL, 'JUG', @j15),
        (2700403, 2700203, NULL, 'XX', @j10), (2700404, NULL, 2700301, 'PRV', @j12), (2700405, 2700201, NULL, 'CLO', @j8);
    INSERT INTO v2.BORDEREAU VALUES (2700501, @transmis, 'B', '3', 51), (2700502, NULL, 'A_PCL', '2', NULL);
    INSERT INTO v2.BODACC VALUES
        (2700601, 2700401, NULL, '1', 2700601, 'C', @j5, NULL, NULL, NULL, NULL, 'Ouverture RJ ALPHA'),
        (2700602, 2700402, 2700501, '1', 2700602, 'M', @j30, 'B2706', 'P26-1', @j25, 'F2706', 'Rectificatif ALPHA'),
        (2700603, 2700403, NULL, '1', 2700603, 'C', @j5, NULL, NULL, NULL, NULL, 'PC sans numero'),
        (2700604, 2700404, NULL, '1', 2700604, 'S', @j3, NULL, NULL, NULL, NULL, 'Annulation prevention BETA'),
        (2700605, 2700405, NULL, '9', 2700605, 'C', @j4, NULL, NULL, NULL, NULL, 'Annonce supprimee'),
        (2700606, 2700401, NULL, '1', 2700606, 'C', @j70, NULL, NULL, NULL, NULL, 'Annonce ancienne'),
        (2700607, 2700401, NULL, '1', 2700607, 'C', @debut, NULL, NULL, NULL, NULL, 'Annonce du premier janvier'),
        (2700608, 2700401, NULL, '1', 2700608, 'C', @veille, NULL, NULL, NULL, NULL, 'Annonce de l annee passee');
    """, ("@j20", jour.AddDays(-20)), ("@j15", jour.AddDays(-15)), ("@j10", jour.AddDays(-10)), ("@j12", jour.AddDays(-12)), ("@j8", jour.AddDays(-8)),
    ("@transmis", $"{jour.AddDays(-29):dd/MM/yyyy} 14:57:51"), ("@j5", jour.AddDays(-5)), ("@j30", jour.AddDays(-30)), ("@j25", jour.AddDays(-25)),
    ("@j3", jour.AddDays(-3)), ("@j4", jour.AddDays(-4)), ("@j70", jour.AddDays(-70)), ("@debut", debutAnnee), ("@veille", debutAnnee.AddHours(-1)));

await Sql("ALTER TABLE v2.BODACC ADD BDCCR_ETAT_XML varchar(2);");
await Sql("UPDATE v2.BODACC SET BDCCR_ETAT_XML='1' WHERE BDCCR_ID_BDCRC=2700602;");
async Task<AnnoncesBodaccLues> Bodacc()
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    return await LectureBodacc.LireAsync(cn, jour.AddHours(15), CancellationToken.None);
}
string Ann(IEnumerable<AnnonceBodaccLue> l) => string.Join(",", l.Select(a => a.NumAnnonce));

await Sql("INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_JUD_DATE', 'Debut BODACC judiciaire', @v);", ("@v", jour.AddDays(-60).ToString("dd/MM/yyyy")));
var bodacc = await Bodacc();
Exiger(Ann(bodacc.Lignes) == "2700602,2700601,2700604" && bodacc.Du == jour.AddDays(-60) && bodacc.Au == jour,
    $"BODACC, periode du reglage BODACC_JUD_DATE (J-60) a aujourd'hui : ordre de la date d'envoi ; sans l'annonce supprimee (etat 9), " +
    $"ni la PC sans numero, ni le second etablissement, ni l'annonce de J-70 ({Ann(bodacc.Lignes)})");
var envoyee = bodacc.Lignes[0];
Exiger(envoyee is { NumPc: "P2700202", TypeAnnonce: "Rectification", CodeEvePro: "JUG", NumBord: "B2706", NumFact: "F2706", NumParution: "P26-1", Dossier: "2019B27001" }
       && envoyee.Envoyee && envoyee.Envoi == jour.AddDays(-30) && envoyee.PrevueEnvoi == jour.AddDays(-30) && envoyee.Parution == jour.AddDays(-25)
       && envoyee.Transmission == jour.AddDays(-29) && envoyee.DateEvePro == jour.AddDays(-15),
    $"BODACC historique transmis malgré un avis à 1 : dates d'envoi et de transmission distinctes, PC, parution, facture, dossier ({envoyee})");
Exiger(bodacc.Lignes[1] is { Envoi: null, TypeAnnonce: "Création", NumPc: "P2700201", NumBord: "" } && bodacc.Lignes[1].PrevueEnvoi == jour.AddDays(-5),
    "annonce A ENVOYER (sans bordereau) : pas de date d'envoi, sa date prevue ; type C = Création");
Exiger(bodacc.Lignes[2] is { NumPc: "V2700301", TypeAnnonce: "Annulation", Dossier: "2021B27002", Envoi: null },
    "une prevention (sans etablissement) : son numero, son dossier ; type S = Annulation");
await Sql("DELETE FROM soc.Reglage WHERE Code = 'BODACC_JUD_DATE'; INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_JUD_DATE', 'Debut BODACC judiciaire', @v);",
    ("@v", jour.AddDays(-70).ToString("dd/MM/yyyy")));
Exiger(Ann((await Bodacc()).Lignes) == "2700606,2700602,2700601,2700604", "jumeau : le reglage a J-70 fait entrer l'annonce de J-70");
await Sql("DELETE FROM soc.Reglage WHERE Code = 'BODACC_JUD_DATE';");
var parDefaut = await Bodacc();
var attendues = new (string Id, DateTime Envoi)[] { ("2700606", jour.AddDays(-70)), ("2700602", jour.AddDays(-30)), ("2700601", jour.AddDays(-5)),
                                                    ("2700604", jour.AddDays(-3)), ("2700607", debutAnnee), ("2700608", debutAnnee.AddHours(-1)) }
    .Where(a => a.Envoi >= debutAnnee).OrderBy(a => a.Envoi).Select(a => a.Id);
Exiger(Ann(parDefaut.Lignes) == string.Join(",", attendues) && parDefaut.Du == debutAnnee,
    $"sans reglage : du 1er janvier (OPE_RECH_BOD.cs:65) -- l'annonce du 1er janvier a 0 h est dedans, celle de la veille a 23 h dehors ({Ann(parDefaut.Lignes)})");

// ============================================================ 1d. DOSSIERS OUVERTS (LectureDossiersOuverts.cs)

await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var dossiers = await LectureDossiersOuverts.LireAsync(cn, CancellationToken.None);
    Exiger(dossiers.Total == 2 && dossiers.Lignes.Select(d => d.Numero).SequenceEqual(["2021B27002", "2019B27001"])
           && dossiers.Lignes[1] is { Denomination: "ALPHA BASE SARL", Forme: "SARL", Siren: "412700001" } && dossiers.Lignes[1].Immatriculation == new DateTime(2019, 3, 12)
           && dossiers.Lignes[0].Forme == "ZZ",
        "dossiers : les derniers immatricules en tete ; la forme par son abrege (FORME_JURIDIQUE_UTI), a defaut son code");
}

// ============================================================ 2. LES ROUTES, PAR LE VRAI SERVEUR EN MEMOIRE

await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Warning);
    s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
});
await app.StartAsync();
var http = app.GetTestClient();
http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var tout = new RechercheDemandes(null, null, null, null, null, [], false, 50);
// Les demandes de la base a ce moment : les 4 de la section 1a et les 3 des arrivees (1b).
var maintenant = await Demandes();
Exiger(maintenant.Total == 7 && Numeros(maintenant.Lignes) == "2700120,2700111,2700110,2700014,2700012,2700011,2700010",
    $"les demandes des arrivees sont des demandes comme les autres ({Numeros(maintenant.Lignes)})");

var parRoute = await (await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesEcransMain.Demandes, Greffe), tout, json)).Content.ReadFromJsonAsync<DemandesLues>(json);
Exiger(parRoute is { Total: 7 } && Numeros(parRoute.Lignes) == Numeros(maintenant.Lignes), $"route des demandes : les lignes de la lecture ({parRoute?.Total})");
var anonyme = app.GetTestClient();
Exiger((await anonyme.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesEcransMain.Demandes, Greffe), tout, json)).StatusCode == HttpStatusCode.Unauthorized,
    "route : sans session -> 401");
var absent = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesEcransMain.Demandes, GreffeAbsent), tout, json);
var muet = await http.GetAsync(RoutesEcransMain.Pour(RoutesEcransMain.Bodacc, GreffeMuet));
Exiger(absent.StatusCode == HttpStatusCode.NotFound && muet.StatusCode == HttpStatusCode.ServiceUnavailable,
    $"route : greffe absent du catalogue -> 404 ({(int)absent.StatusCode}), base muette -> 503 ({(int)muet.StatusCode}), sans repli");
Exiger(ServeurRig.Decouvrir(typeof(ServeurRig).Assembly).Any(m => m.GetType().Name == "ModuleEcransMain"),
    "le module des ecrans faits main est trouve par reflexion, sans toucher Serveur/ServeurRig.cs");

// ============================================================ 3. LES PONTS DES CINQ ECRANS

Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
ClientServeur client;
try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
var nomsDemo = JeuDemo.Demandes.Select(d => d.Numero).ToHashSet();
var critDemandes = new CriteresDemandes("", "", "", null, null, [], false, false, 50);

var demBase = await EcranDemandes.TrouverAsync(client, Greffe, critDemandes, []);
Exiger(demBase is { Mode: "serveur", Message: null, Total: 7 } && demBase.Lignes.Select(l => l.Numero).SequenceEqual(maintenant.Lignes.Select(d => d.Numero))
       && !demBase.Lignes.Any(l => nomsDemo.Contains(l.Numero)) && demBase.Lignes.All(l => !l.Alerte)
       && demBase.Lignes.Single(l => l.Numero == "2700010") is { Creation: var c, Validation: var v, TraitementLibelle: "Depot des comptes annuels" }
       && c == jour.AddDays(-10).ToString("dd/MM/yyyy") && v == jour.AddDays(-2).ToString("dd/MM/yyyy"),
    "pont Demandes branche : les demandes de la base (aucune de JeuDemo), dates jj/mm/aaaa, aucune en alerte");
Exiger((await EcranDemandes.TrouverAsync(client, Greffe, critDemandes with { CritAlerte = true }, [])).Lignes.Length == 0,
    "pont Demandes : « Alerte uniquement » ne rend rien en base (RIG v2 n'a pas d'alerte par demande), pas toute la base");
var demDemo = await EcranDemandes.TrouverAsync(null, null, critDemandes, []);
Exiger(demDemo.Mode == "demo" && demDemo.Lignes.Length > 0 && demDemo.Lignes.All(l => nomsDemo.Contains(l.Numero)),
    "pont Demandes sans serveur : la demonstration JeuDemo, en mode « demo » (l'ecran la marque « exemple »)");
var demSansGreffe = await EcranDemandes.TrouverAsync(client, null, critDemandes, []);
var demPanne = await EcranDemandes.TrouverAsync(client, GreffeAbsent, critDemandes, []);
Exiger(demSansGreffe is { Mode: "sans-greffe", Lignes.Length: 0 } && demPanne is { Mode: "erreur", Lignes.Length: 0 } && demPanne.Message?.Contains(GreffeAbsent) == true,
    $"pont Demandes sans greffe / greffe absent : le motif, AUCUNE ligne (jamais JeuDemo a la place) ({demPanne.Message})");

var critArrivee = new CriteresArrivee("", "", "", "", "", null, null, false, false, 50);
var arrBase = await EcranArrivee.TrouverAsync(client, Greffe, critArrivee);
Exiger(arrBase is { Mode: "serveur", Total: 3, ANumeriser: 1 } && arrBase.Lignes.Select(l => l.Numero).SequenceEqual(["A27000101", "A27000102", "A27000103"])
       && arrBase.Lignes[0].Horodatage == jour.AddDays(-1).AddHours(10).ToString("dd/MM/yyyy HH:mm") && arrBase.Lignes[0].ModeLisible == "Poste"
       && arrBase.Modes.Any(m => m is { Code: "EDI", Libelle: "Edi" }),
    "pont Arrivee branche : le courrier de la base, horodatage jj/mm/aaaa hh:mm, modes de MODE_ARRIVEE");
var arrDemo = await EcranArrivee.TrouverAsync(null, null, critArrivee);
Exiger(arrDemo.Mode == "demo" && arrDemo.Lignes.Length > 0 && arrDemo.Lignes.All(l => JeuDemo.Arrivees.Any(a => a.Numero == l.Numero)),
    "pont Arrivee sans serveur : JeuDemo.Arrivees, mode « demo »");

var fluxBase = await EcranTeletransmission.FluxAsync(client, Greffe, "EDI");
var tousFlux = await EcranTeletransmission.FluxAsync(client, Greffe, "TOUS");
Exiger(fluxBase is { Mode: "serveur" } && fluxBase.Flux.Select(f => f.Numero).SequenceEqual(["A27000102"])
       && fluxBase.Dernier == $"dernier flux : {jour.AddDays(-2).AddHours(9):dd/MM/yyyy HH:mm}" && tousFlux.Flux.Length == 3,
    "pont Teletransmissions branche : les arrivees EDI de la base (TOUS : les trois), et le dernier flux");
Exiger((await EcranTeletransmission.FluxAsync(null, null, "EDI")) is { Mode: "demo", Flux.Length: > 0 }, "pont Teletransmissions sans serveur : JeuDemo, mode « demo »");
Exiger((await EcranTeletransmission.FluxAsync(client, GreffeAbsent, "EDI")) is { Mode: "erreur", Flux.Length: 0, Dernier: EcranTeletransmission.SansFlux },
    "pont Teletransmissions, greffe absent : aucun flux, le motif");

await Sql("INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_JUD_DATE', 'Debut BODACC judiciaire', @v);", ("@v", jour.AddDays(-60).ToString("dd/MM/yyyy")));
var bodBase = await EcranBodacc.AnnoncesAsync(client, Greffe);
Exiger(bodBase is { Mode: "serveur", Total: 3 } && bodBase.Annonces.Select(a => a.NumAnnonce).SequenceEqual(["2700602", "2700601", "2700604"])
       && bodBase.Aujourdhui == jour.ToString("yyyy-MM-dd") && bodBase.Periode == $"du {jour.AddDays(-60):dd/MM/yyyy} au {jour:dd/MM/yyyy}"
       && bodBase.Annonces[0] is { Envoi: var envoi, NumBord: "B2706", Dossier: "2019B27001" } && envoi == jour.AddDays(-30).ToString("yyyy-MM-dd")
       && bodBase.Annonces[1] is { Envoi: null, Parution: null },
    "pont BODACC branche : les annonces de la base, dates aaaa-mm-jj (null = a envoyer), la vraie date du jour, la periode de RIG v2");
var bodDemo = await EcranBodacc.AnnoncesAsync(null, null);
Exiger(bodDemo is { Mode: "demo", Annonces.Length: 0, Periode: "" } && bodDemo.Aujourdhui == JeuDemo.Aujourdhui.ToString("yyyy-MM-dd"),
    "pont BODACC sans serveur : mode « demo », la date du jeu ; l'ecran garde ses annonces d'exemple");

// BodaccBordereau met déjà l'avis PCL à 2. Le bordereau n'est encore qu'en attente du transport.
await Sql("""
    UPDATE v2.BODACC SET BDCCR_ID_BRDRC=2700502, BDCCR_NUM_BORDEREAU='B2707',
        BDCCR_ETAT_BODACC='2', BDCCR_ETAT_XML='2' WHERE BDCCR_ID_BDCRC=2700601;
    """);
var preparee = (await Bodacc()).Lignes.Single(a => a.NumAnnonce == "2700601");
Exiger(preparee is { NumBord: "B2707", Envoyee: false, Envoi: null, Transmission: null } && preparee.PrevueEnvoi == jour.AddDays(-5),
    $"BODACC PCL préparé : date prévue conservée, aucun envoi ({preparee.Envoi:dd/MM/yyyy})");
var attenteBodacc = await EcranBodacc.AnnoncesAsync(client, Greffe);
Exiger(attenteBodacc.Annonces.Count(a => !a.Envoyee && a.Envoi is null) == 2 &&
    (await EcranBodacc.ChercherAsync(client, Greffe, "Ouverture RJ")).Annonces.Single() is { NumBord: "B2707", Envoyee: false, Envoi: null },
    "BODACC en attente dans la liste et la recherche, un seul envoi historique");
await Sql("UPDATE v2.BORDEREAU SET BRDRC_DATE_TRANSMISSION='invalide' WHERE BRDRC_ID_BRDRC=2700502;");
Exiger((await Bodacc()).Lignes[1] is { Envoyee: false, Envoi: null, Transmission: null }, "BODACC PCL : date illisible sans confirmation");
await Sql("UPDATE v2.BODACC SET BDCCR_DATE_ENVOI=NULL WHERE BDCCR_ID_BDCRC=2700601;");
Exiger((await Bodacc()).Lignes.Single(a => a.NumAnnonce == "2700601") is { Envoyee: false, PrevueEnvoi: null, Envoi: null },
    "BODACC PCL préparé sans date prévue : visible sans date inventée");
await Sql("""
    UPDATE v2.BODACC SET BDCCR_DATE_ENVOI=@prevue WHERE BDCCR_ID_BDCRC=2700601;
    UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML='3', BRDRC_ID_TRANSMISSION_XML=52, BRDRC_DATE_TRANSMISSION=@date
    WHERE BRDRC_ID_BRDRC=2700502;
    """, ("@prevue", jour.AddDays(-5)), ("@date", $"{jour.AddDays(-1):dd/MM/yyyy} 18:02:13"));
var relueBodacc = (await EcranBodacc.AnnoncesAsync(client, Greffe)).Annonces.Single(a => a.NumAnnonce == "2700601");
Exiger(relueBodacc.Envoyee && relueBodacc.Envoi == jour.AddDays(-5).ToString("yyyy-MM-dd") && relueBodacc.Transmission == jour.AddDays(-1).ToString("yyyy-MM-dd"),
    "BODACC PCL historique relu : les deux dates de l'ancien système restent distinctes");
await Sql("""
    INSERT edi.BodaccApplication (IdFichier, CodeGreffe, Empreinte) VALUES (52, @g, 0x52);
    INSERT edi.BodaccEnvoi (IdFichier, IdBordereau, IdAnnonce, ConfirmeLe) VALUES (52, 2700502, NULL, @date);
    """, ("@g", Greffe), ("@date", jour.AddDays(-1).AddHours(18)));
var apresBodacc = await EcranBodacc.AnnoncesAsync(client, Greffe);
var appliquee = apresBodacc.Annonces.Single(a => a.NumAnnonce == "2700601");
Exiger(apresBodacc.Annonces.Count(a => a.Envoyee) == 2 && appliquee.Envoyee && appliquee.Envoi == appliquee.Transmission
       && appliquee.Envoi == jour.AddDays(-1).ToString("yyyy-MM-dd") && appliquee.PrevueEnvoi == jour.AddDays(-5).ToString("yyyy-MM-dd"),
    "BODACC PCL appliqué : date du retour et date prévue distinctes dans le pont");
await Sql("""
    DELETE edi.BodaccEnvoi WHERE IdFichier=52;
    UPDATE v2.BORDEREAU SET BRDRC_ETAT_XML='2', BRDRC_ID_TRANSMISSION_XML=NULL, BRDRC_DATE_TRANSMISSION=NULL WHERE BRDRC_ID_BRDRC=2700502;
    UPDATE v2.BODACC SET BDCCR_ID_BRDRC=2700502, BDCCR_NUM_BORDEREAU='B2707', BDCCR_ETAT_XML='1' WHERE BDCCR_ID_BDCRC=2700604;
    """);
foreach (var famille in new[] { "A", "B", "C" })
{
    await Sql("UPDATE v2.BORDEREAU SET BRDRC_TYPE_BODACC=@type WHERE BRDRC_ID_BRDRC=2700502;", ("@type", famille));
    var avis = (await Bodacc()).Lignes.Where(a => a.NumBord == "B2707").ToArray();
    Exiger(avis is [{ Envoyee: true, Envoi: null, Transmission: null }, { Envoyee: false, Envoi: null, Transmission: null }],
        $"BODACC {famille} partiel historique : seul l'avis à 2 est envoyé, aucune date fabriquée");
}
await Sql("""
    INSERT edi.BodaccEnvoi (IdFichier, IdBordereau, IdAnnonce, ConfirmeLe) VALUES (52, 2700502, 2700601, @date);
    """, ("@date", jour.AddDays(-2)));
var partiels = (await Bodacc()).Lignes.Where(a => a.NumBord == "B2707").ToArray();
Exiger(partiels is [{ Envoyee: true, Transmission: null }, { Envoyee: false, Envoi: null, Transmission: null }]
    && partiels[0].Envoi == jour.AddDays(-2), "BODACC C partiel : le retour ne date que l'avis appliqué");
await Sql("""
    DELETE edi.BodaccEnvoi WHERE IdFichier=52;
    DELETE edi.BodaccApplication WHERE IdFichier=52;
    UPDATE v2.BODACC SET BDCCR_ID_BRDRC=NULL, BDCCR_NUM_BORDEREAU=NULL, BDCCR_ETAT_XML=NULL, BDCCR_ETAT_BODACC='1'
    WHERE BDCCR_ID_BRDRC=2700502;
    DELETE v2.BORDEREAU WHERE BRDRC_ID_BRDRC=2700502;
    """);
if (args is ["--bodacc"])
{
    Console.WriteLine("BODACC avant " + JsonSerializer.Serialize(attenteBodacc, json));
    Console.WriteLine("BODACC après " + JsonSerializer.Serialize(apresBodacc, json));
    await app.StopAsync();
    Console.WriteLine($"Lecture et pont BODACC, sections 1 à 3 jusqu'à BODACC : {echecs.Count} échec(s).");
    return echecs.Count == 0 ? 0 : 1;
}

var ouvBase = await EcranOuvertureDossier.VueAsync(client, Greffe);
Exiger(ouvBase is { Mode: "serveur", Total: 2 } && ouvBase.Ouverts.Select(o => o.Numero).SequenceEqual(["2021B27002", "2019B27001"])
       && ouvBase.Ouverts.All(o => o is { Capital: "", Monnaie: "", Origine: "" }) && ouvBase.Ouverts[1].Immatriculation == "12/03/2019",
    "pont Ouvrir un dossier branche : les dossiers de la base, sans capital, monnaie ni origine inventes");
var avant = await Compter("SELECT COUNT(*) FROM rcs.Dossier") + await Compter("SELECT COUNT(*) FROM rcs.Identite");
var refus = await EcranOuvertureDossier.OuvrirAsync(client, Greffe,
    new FicheOuverture("Guichet unique (INPI)", "512700099", new DateOnly(2026, 11, 26), "SOCIETE BANC", "SAS", 1000m, "EUR"));
var apres = await Compter("SELECT COUNT(*) FROM rcs.Dossier") + await Compter("SELECT COUNT(*) FROM rcs.Identite");
Exiger(refus is { Bloquant: true, Message: EcranOuvertureDossier.SansEcritureV2 } && refus.Ouverts.Length == 2 && avant == apres,
    $"pont Ouvrir un dossier branche : « Ouvrir » refuse et le dit, RIEN n'est ecrit ({avant} -> {apres} fiches)");
Exiger((await EcranOuvertureDossier.VueAsync(null, null)) is { Mode: "demo" }, "pont Ouvrir un dossier sans serveur : la demonstration, mode « demo »");
var ouvPanne = await EcranOuvertureDossier.OuvrirAsync(client, GreffeMuet, new FicheOuverture("", "512700099", null, "X", "SAS", 1m, "EUR"));
Exiger(ouvPanne is { Bloquant: true, Ouverts.Length: 0 } && ouvPanne.Message != EcranOuvertureDossier.SansEcritureV2,
    $"pont Ouvrir un dossier, base muette : le motif de la panne, pas le refus d'ecriture ({ouvPanne.Message})");

// ============================================================ 4. DEPOTS JUDICIAIRES (LectureDepotsJud.cs, lot 5)
// « Dépôts judiciaires » (PROC_DEPOTJUD), branche au lot 5 du plan : la serie JROP de la recherche (PROC_DEPOTJUD.Designer.cs:121),
// le dernier evenement SURVENU, « a facturer » sans client sur les factures des demandes de l'affaire (PROC_DEPOTJUD.cs:58-64),
// la demande qui tient l'instance (2J, en cours ou W/I/N). Joue en dernier : ses demandes n'entrent dans aucun controle
// precedent. Identifiants 1 530 0xx (lot 5 : 1 500 000 a 1 599 999).
await Sql("""
    ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
    ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_INSTN int NULL, EVNPR_SURVENU bit NULL;
    CREATE TABLE v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM int NOT NULL PRIMARY KEY, DSSDM_ID_DMND int NOT NULL,
        DSSDM_CODE_SEQUENCEUR varchar(20) NOT NULL, DSSDM_VALEUR_SEQUENCEUR varchar(100) NULL);
    CREATE TABLE v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEAFFAIR_TYPE_NUM_ROLE varchar(5) NULL);
    CREATE TABLE v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_NATUREAFFA_LIBELLE_ECRAN varchar(75) NULL);
    CREATE TABLE v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEEVEPRO_LIBELLE_ECRAN varchar(70) NULL);
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL,
        INSTN_CODE_AFFAIRE varchar(10) NULL, INSTN_NATURE_AFFAIRE varchar(10) NULL, INSTN_DATE_ENROLEMENT datetime NULL, INSTN_ID_AFFRE int NULL);
    """);
// 1530001 (JROP) : une facture a un client sur une demande de son affaire, deux evenements survenus et un a venir plus recent ;
// 1530002 (JROP) : une facture SANS client (jumeau : a facturer), tenue par une demande en cours, sans nature ni evenement ;
// 1530003 (JRCT) : hors de la serie de la recherche (jumeau de 1530001, meme affaire).
await Sql("""
    INSERT INTO v2.CODE_AFFAIRE VALUES ('OP53', 'JROP'), ('CT53', 'JRCT');
    INSERT INTO v2.NATURE_AFFAIRE VALUES ('N53', 'Opposition du banc');
    INSERT INTO v2.CODE_EVE_PRO VALUES ('JUG53', 'Jugement du banc'), ('ASS53', 'Assignation du banc');
    INSERT INTO v2.INSTANCE VALUES
        (1530001, '2026J53001', 'DEPOT ALPHA # DEPOT BETA', 'OP53', 'N53', '20260203', 1530101),
        (1530002, '2026J53002', 'DEPOT GAMMA', 'OP53', NULL, '20260204', 1530102),
        (1530003, '2026J53003', 'DEPOT HORS SERIE', 'CT53', 'N53', '20260205', 1530101);
    INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU) VALUES
        (1530011, 1530001, 'ASS53', '20260201', 1), (1530012, 1530001, 'JUG53', '20260205', 1), (1530013, 1530001, 'ASS53', '20260301', 0);
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_ID_AFFRE) VALUES
        (1530201, 'D1530201', 'V', 0, 'MJUD', 1530101), (1530202, 'D1530202', 'V', 0, 'MJUD', 1530102),
        (1530203, 'D1530203', 'Q', 1, 'MJUD', NULL);
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN) VALUES ('F1530201', 'D1530201', 2700001), ('F1530202', 'D1530202', NULL);
    INSERT INTO v2.DOSSIER_DEMANDE VALUES (1530251, 1530203, '2J', '1530002');
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var depots = await LectureDepotsJud.LireAsync(cn, CancellationToken.None);
    Exiger(depots.Total == 2 && depots.Lignes.Select(d => d.Numero).SequenceEqual(["2026J53002", "2026J53001"]),
        $"depots judiciaires : la serie JROP seule (2026J53003, JRCT, ecartee), role decroissant ({string.Join(",", depots.Lignes.Select(d => d.Numero))})");
    Exiger(depots.Lignes[1] is { Denomination: "DEPOT ALPHA # DEPOT BETA", Nature: "Opposition du banc", DernierEvenement: "Jugement du banc", DemandeEnCours: "", AFacturer: false }
           && depots.Lignes[1].DateEvenement == new DateTime(2026, 2, 5) && depots.Lignes[1].Enrolement == new DateTime(2026, 2, 3),
        "depots judiciaires : le dernier evenement SURVENU (pas celui a venir), la nature par son libelle ; une facture a un client : rien a facturer");
    Exiger(depots.Lignes[0] is { Nature: "", DernierEvenement: "", DemandeEnCours: "D1530203", AFacturer: true } && depots.Lignes[0].DateEvenement is null,
        "depots judiciaires : facture sans client -> a facturer (PROC_DEPOTJUD.cs:58-64) ; la demande en cours qui la tient (2J)");
    var un = await LectureDepotsJud.LireAsync(cn, CancellationToken.None, plafond: 1);
    Exiger(un.Lignes.Length == 1 && un.Total == 2, $"depots judiciaires : plafond 1 -> une ligne, total 2 ({un.Total})");
}
var depotsRoute = await http.GetFromJsonAsync<InstancesDepotLues>(RoutesEcransMain.Pour(RoutesDepotsJud.Instances, Greffe), json);
Exiger(depotsRoute is { Total: 2 } && depotsRoute.Lignes[0].Numero == "2026J53002", "route des depots judiciaires : les lignes de la lecture");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesDepotsJud.Instances, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "route des depots judiciaires : greffe absent -> 404, sans repli");
var depBase = await EcranDepotsJud.VueAsync(client, Greffe);
Exiger(depBase is { Mode: "serveur", Total: 2 } && depBase.Lignes[1] is { Etat: "Libre", Statut: "ok", Ouverture: "2026-02-03", DernierEvenement: "Jugement du banc (05/02/2026)", Dossier: "2026J53001", Chambre: "", AFacturer: false }
       && depBase.Lignes[0] is { Etat: "En cours", Statut: "attente", AFacturer: true }
       && !depBase.Lignes.Any(l => EcranDepotsJud.Exemple().Lignes.Any(e => e.Numero == l.Numero)),
    "pont Depots judiciaires branche : les instances de la base (aucune de la demonstration), « En cours » si une demande la tient, le dossier = l'instance");
Exiger((await EcranDepotsJud.VueAsync(null, null)) is { Mode: "demo", Lignes.Length: 4 }, "pont Depots judiciaires sans serveur : la demonstration, mode « demo »");
Exiger((await EcranDepotsJud.VueAsync(client, GreffeAbsent)) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont Depots judiciaires, greffe absent : le motif, AUCUNE ligne");

// ============================================================ 5. AUDIENCES (LectureAudiences.cs, LectureGestionAudiences.cs, lot 7)
// « Créer une audience » (PROC_AUDIENCE) : les listes de saisie (valeurs *_UTILISABLE_SAISIE, types d'AUDIENCE seuls,
// OPE_CREATION_AUDIENCE.cs:30-36) et les audiences a venir (AUDNC_AUDIENCE = 1, du jour et apres, affaires au role).
// « Gestion des audiences » (PROC_GESTAUDS) : AUDIENCE_CABINET_SUPPRIMEE, cabinets et audiences, date puis heure
// (OPE_RECHERCHE_GESTAUDS.cs:170, :285-290, :352-357). Identifiants 1 790 0xx (lot 7 : 1 700 000 a 1 799 999).
await Sql("""
    CREATE TABLE v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPECLASSE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPECLASSE_UTILISABLE_SAISIE bit NOT NULL);
    CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_ABREGE varchar(16) NULL, JUG_CIVILITE varchar(7) NOT NULL, JUG_NOM varchar(35) NOT NULL,
        JUG_PRENOM varchar(20) NULL);
    """);
// Listes : un type de CABINET (R_TYPEAUDCAB_AUDIENCE = 0) et une valeur non utilisable en saisie, ecartes (jumeaux des retenus).
// Audiences : 1790001 aujourd'hui (borne : retenue, 2 affaires), 1790002 dans 10 jours (non disponible web), 1790003 hier (ecartee),
// 1790004 un CABINET dans 5 jours (ecarte), 1790005 dans 10 jours a 08:30 (avant 1790002 : l'heure ordonne a date egale).
await Sql("""
    INSERT INTO pcol.TypeAudience (Code, Libelle, EstActif, EstAudience) VALUES
        ('AC79', 'Audience contentieuse 79', 1, 1), ('AX79', 'Audience hors saisie 79', 0, 1), ('CB79', 'Cabinet 79', 1, 0),
        ('AUD', 'Audience des lots 14 et 19', 0, 1), ('B9', 'Audience du lot 19', 0, 1);   -- hors saisie : les listes de saisie ne les montrent pas
    INSERT INTO pcol.Chambre (Code, Libelle, EstActif) VALUES ('C179', 'Chambre un 79', 1), ('C979', 'Chambre close 79', 0), ('2', 'Chambre 2', 0);
    INSERT INTO pcol.Section (Code, Libelle, EstActif) VALUES ('S179', 'Section un 79', 1), ('S979', 'Section close 79', 0);
    INSERT INTO v2.TYPE_CLASSEMENT VALUES ('RE79', 'Renvoi 79', 1), ('XX79', 'Classement clos 79', 0);
    INSERT INTO pcol.Cabinet (Code, Libelle) VALUES ('CAB79', 'Cabinet du banc 79');
    INSERT INTO v2.JUGE VALUES (1790201, 'JB79', 'M.', 'MARTIN', 'Paul'), (1790202, 'JV79', 'Mme', '', NULL);
    -- La civilite du greffier existe (ref.GreffierAssermente.Civilite -> ref.Civilite, REF-001).
    INSERT INTO ref.Civilite (Code) SELECT 'MME' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = 'MME');
    SET IDENTITY_INSERT ref.GreffierAssermente ON; INSERT INTO ref.GreffierAssermente (Id, Abrege, Civilite, Nom, Prenom) VALUES (1790301, 'GB79', 'Mme', 'DURAND', 'Anne'); SET IDENTITY_INSERT ref.GreffierAssermente OFF;
    """);
await Sql("""
    SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, TypeAudience, DateAudience, Heure, EstPublique, Chambre, Section, EstNonDisponibleWeb) VALUES
        (1790001, 1, 'AC79', @j0, '14:00', 1, 'C179', 'S179', 0),
        (1790002, 1, 'AC79', @j10, '09:00', 0, 'C179', NULL, 1),
        (1790003, 1, 'AC79', @jm1, '09:00', 1, 'C179', 'S179', 0),
        (1790004, 0, 'CB79', @j5, '10:00', 0, NULL, NULL, 0),
        (1790005, 1, 'AC79', @j10, '08:30', 1, 'C179', 'S179', 0); SET IDENTITY_INSERT pcol.Audience OFF;
    SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdAudience, NumeroOrdre, TypeClassement) VALUES
        (1790101, 1790001, 1, 'RE79'), (1790102, 1790001, 2, 'RE79'), (1790103, 1790003, 3, 'RE79'); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
    INSERT INTO soc.LigneSupprimee (TableV3, IdLigne, Contenu, SupprimeePar, SupprimeeLe)
    SELECT 'pcol.Audience', v.IdAudience,
        (SELECT v.EstAudience, v.TypeAudience, v.TypesClassementAdmis, v.DateAudience, v.Heure, v.EstPublique, v.Chambre, v.Section, v.IdJuge, v.IdGreffierAssermente, v.Cabinet, v.EstNonDisponibleWeb, v.DiffuseeLe FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
        v.SupprimeePar, v.SupprimeeLe
    FROM (VALUES
        (1790401, 1790091, 1, 'AC79', 'RE79', '20260305', '14:00', 1, 'C179', 'S179', NULL, NULL, NULL, 1, '20260307', 'agent.y', '20260306'),
        (1790402, 1790092, 0, 'CB79', NULL, '20260303', '09:00', 0, NULL, NULL, 1790201,
         1790301, 'CAB79', 0, NULL, 'agent.x', '20260304'),
        (1790403, 1790093, 0, 'CB79', NULL, '20260303', '08:00', 0, NULL, NULL, 1790202, NULL, NULL, 0, NULL, 'agent.z', '20260304')
    ) AS v (Id, IdAudience, EstAudience, TypeAudience, TypesClassementAdmis, DateAudience, Heure, EstPublique, Chambre, Section, IdJuge, IdGreffierAssermente, Cabinet, EstNonDisponibleWeb, DiffuseeLe, SupprimeePar, SupprimeeLe) ORDER BY v.Id;
    """, ("@j0", jour), ("@j10", jour.AddDays(10)), ("@jm1", jour.AddDays(-1)), ("@j5", jour.AddDays(5)));
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var aud = await LectureAudiences.LireAsync(cn, jour, CancellationToken.None);
    Exiger(aud.Total == 3 && aud.Lignes.Select(a => (a.Date, a.Heure)).SequenceEqual([(jour, "14:00"), (jour.AddDays(10), "08:30"), (jour.AddDays(10), "09:00")]),
        $"audiences a venir : du jour (borne retenue) et apres, la veille et le cabinet ecartes, date puis heure ({string.Join(",", aud.Lignes.Select(a => a.Heure))})");
    Exiger(aud.Lignes[0] is { Type: "Audience contentieuse 79", Chambre: "Chambre un 79", Section: "Section un 79", Publique: true, NonDisponibleWeb: false, Affaires: 2 }
           && aud.Lignes[2] is { Publique: false, NonDisponibleWeb: true, Affaires: 0, Section: "" },
        "audiences a venir : libelles du type, de la chambre et de la section ; affaires au role (APPEL_AFFAIRE) ; publique et non disponible web");
    Exiger(aud.Types.SequenceEqual(["Audience contentieuse 79"]) && aud.Chambres.SequenceEqual(["Chambre un 79"]) && aud.Sections.SequenceEqual(["Section un 79"])
           && aud.Classements.SequenceEqual(["Renvoi 79"]),
        "listes de la creation : utilisables en saisie seulement, types d'AUDIENCE seuls (le cabinet ecarte)");
    var un = await LectureAudiences.LireAsync(cn, jour, CancellationToken.None, plafond: 1);
    Exiger(un.Lignes.Length == 1 && un.Total == 3, $"audiences a venir : plafond 1 -> une ligne, total 3 ({un.Total})");

    var sup = await LectureGestionAudiences.LireAsync(cn, CancellationToken.None);
    Exiger(sup.Total == 3 && sup.Lignes.Select(s => s.Heure).SequenceEqual(["08:00", "09:00", "14:00"]),
        $"audiences supprimees : cabinets ET audiences, date puis heure ({string.Join(",", sup.Lignes.Select(s => s.Heure))})");
    Exiger(sup.Lignes[1] is { Cabinet: true, CodeCabinet: "CAB79 - Cabinet du banc 79", Juge: "JB79 - M. MARTIN Paul", Greffier: "GB79 - Mme DURAND Anne", AuteurSuppression: "agent.x" }
           && sup.Lignes[0] is { Cabinet: true, Juge: "", Greffier: "", CodeCabinet: "" },
        "audiences supprimees, cabinet : « code - libelle », juge et greffier « abrege - civilite nom prenom » ; sans nom, vides (OPE_RECHERCHE_GESTAUDS.cs:279-323)");
    Exiger(sup.Lignes[2] is { Cabinet: false, Chambre: "C179 - Chambre un 79", Section: "S179", TypeClassement: "RE79", Publique: true, NonDisponibleWeb: true }
           && sup.Lignes[2].DateDiffusion == new DateTime(2026, 3, 7) && sup.Lignes[2].DateSuppression == new DateTime(2026, 3, 6),
        "audiences supprimees, audience : chambre « code - libelle », section, classement admis, date de diffusion et de suppression");
}
var audRoute = await http.GetFromJsonAsync<AudiencesProgrammeesLues>(RoutesEcransMain.Pour(RoutesAudiences.Programmees, Greffe), json);
Exiger(audRoute is { Total: 3 } && audRoute.Lignes[0].Affaires == 2, "route des audiences : les audiences a venir de la lecture");
var supRoute = await http.GetFromJsonAsync<AudiencesSupprimeesLues>(RoutesEcransMain.Pour(RoutesGestionAudiences.Supprimees, Greffe), json);
Exiger(supRoute is { Total: 3 }, "route des audiences supprimees : les lignes de la lecture");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesAudiences.Programmees, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound
       && (await http.GetAsync(RoutesEcransMain.Pour(RoutesGestionAudiences.Supprimees, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "routes des audiences : greffe absent -> 404, sans repli");
var audBase = await EcranAudiences.VueAsync(client, Greffe);
Exiger(audBase is { Mode: "serveur", Total: 3 } && audBase.Lignes[0] is { Type: "Audience contentieuse 79", Publique: true, Web: true, NbAffaires: 2 }
       && audBase.Lignes[0].Date == jour.ToString("yyyy-MM-dd") && audBase.Lignes[2] is { Web: false }
       && audBase.Chambres.SequenceEqual(["Chambre un 79"]) && !audBase.Types.Intersect(EcranAudiences.Exemple().Types).Any(),
    "pont Creer une audience branche : les audiences et listes de la base (aucune de la demonstration), « publiee sur le web » = non « non disponible web »");
Exiger((await EcranAudiences.VueAsync(null, null)) is { Mode: "demo", Lignes.Length: 3 }, "pont Creer une audience sans serveur : la demonstration, mode « demo »");
Exiger((await EcranAudiences.VueAsync(client, GreffeAbsent)) is { Mode: "erreur", Lignes.Length: 0, Types.Length: 0, Message: not null },
    "pont Creer une audience, greffe absent : le motif, AUCUNE ligne ni liste");
var gesBase = await EcranGestionAudiences.VueAsync(client, Greffe);
Exiger(gesBase is { Mode: "serveur", Total: 3 } && gesBase.Lignes[1] is { Jour: "Mardi", Date: "03/03/2026", Cabinet: true, TypeCabinet: "CB79", Juge: "JB79 - M. MARTIN Paul" }
       && gesBase.Lignes[2] is { Jour: "Jeudi", Cabinet: false, TypeCabinet: "", DateSuppression: "06/03/2026", EnvoiSuppression: "07/03/2026" },
    "pont Gestion des audiences branche : jour en francais, mode de RIG v2 porte par chaque ligne, dates jj/mm/aaaa");
Exiger((await EcranGestionAudiences.VueAsync(null, null)) is { Mode: "demo", Lignes.Length: 5 }, "pont Gestion des audiences sans serveur : la demonstration, mode « demo »");
Exiger((await EcranGestionAudiences.VueAsync(client, GreffeAbsent)) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont Gestion des audiences, greffe absent : le motif, AUCUNE ligne");

// ============================================================ 6. CONSULTATION JUDICIAIRE (LectureConsultationJud.cs, lot 6)
// « Consultation judiciaire » (PROC_CJUD, mode CJUDINFOG), branchee au lot 6 du plan : les enrolements RPJC (DEMAT_RPJC_ENR),
// etat du flux au libelle de eDematEtat (DematEtat.cs:17-47), traitement A / R / vide (ULT_COMBO_ACCEPTE_REFUSE.cs:20-21),
// role de l'instance creee a l'acceptation, du plus recent au plus ancien. Identifiants 1 640 0xx (lot 6 : 1 600 000 a
// 1 699 999). Joue apres les sections 4 et 5 : ses instances et demandes n'y entrent pas (autres tables lues).
await Sql("""
    CREATE TABLE v2.DEMAT_RPJC_ENR (RPJCE_ID_RPJCE int NOT NULL PRIMARY KEY, RPJCE_DATE_CREATION datetime NULL, RPJCE_ETAT varchar(2) NULL,
        RPJCE_ETAT_TRAITEMENT_RIG varchar(2) NULL, RPJCE_DATE_TRAITEMENT_RIG datetime NULL, RPJCE_TYPE_REJET_RIG varchar(100) NULL,
        RPJCE_MOTIF_REJET_RIG varchar(max) NULL, RPJCE_REFERENCE_DEMANDE varchar(10) NULL, RPJCE_ID_DMND int NULL, RPJCE_ID_INSTN int NULL);
    INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT) VALUES (1640101, '2026J64001', 'ENROLE ALPHA');
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS) VALUES (1640201, 'D1640201', 'V', 0, 'CJUD');
    -- 1640001 : accepte, valide par Docapost (4), instance et demande ; 1640002 : integre (1), pas encore traite (jumeau de
    -- 1640001 : ni instance ni demande, sa reference RPVA) ; 1640003 : refuse, rejete (9), le plus ancien ; 1640004 : un etat
    -- hors de eDematEtat (77), montre tel quel.
    INSERT INTO v2.DEMAT_RPJC_ENR VALUES
        (1640001, '20260302 10:00', '4', 'A', '20260303', NULL, NULL, 'R164001', 1640201, 1640101),
        (1640002, '20260303 09:00', '1', NULL, NULL, NULL, NULL, 'R164002', NULL, NULL),
        (1640003, '20260301 08:00', '9', 'R', '20260302', 'Pièce manquante', 'Dossier incomplet', 'R164003', NULL, NULL),
        (1640004, '20260228 08:00', '77', NULL, NULL, NULL, NULL, 'R164004', NULL, NULL);
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var enr = await LectureConsultationJud.LireAsync(cn, CancellationToken.None);
    Exiger(enr.Total == 4 && enr.Lignes.Select(e => e.Id).SequenceEqual([1640002, 1640001, 1640003, 1640004]),
        $"consultation judiciaire : tous les enrolements, du plus recent au plus ancien ({string.Join(",", enr.Lignes.Select(e => e.Id))})");
    Exiger(enr.Lignes[1] is { Role: "2026J64001", Denomination: "ENROLE ALPHA", EtatDemat: "Validé", EtatTraitement: "Accepté", Demande: "D1640201", Reference: "R164001" }
           && enr.Lignes[1].Traitement == new DateTime(2026, 3, 3),
        "consultation judiciaire : accepte (A), valide (4), le role et le nom de l'instance, la demande RIG");
    Exiger(enr.Lignes[0] is { Role: "", Denomination: "", EtatDemat: "Intégré avec succès", EtatTraitement: "En attente", Demande: "" } && enr.Lignes[0].Traitement is null,
        "consultation judiciaire : pas encore traite -> « En attente », sans instance ni demande");
    Exiger(enr.Lignes[2] is { EtatDemat: "Rejeté", EtatTraitement: "Refusé", TypeRejet: "Pièce manquante", MotifRejet: "Dossier incomplet" }
           && enr.Lignes[3].EtatDemat == "77",
        "consultation judiciaire : refuse (R) avec type et motif ; un etat hors eDematEtat reste son code");
    var un = await LectureConsultationJud.LireAsync(cn, CancellationToken.None, plafond: 1);
    Exiger(un.Lignes.Length == 1 && un.Total == 4, $"consultation judiciaire : plafond 1 -> une ligne, total 4 ({un.Total})");
}
var enrRoute = await http.GetFromJsonAsync<EnrolementsLus>(RoutesEcransMain.Pour(RoutesConsultationJud.Enrolements, Greffe), json);
Exiger(enrRoute is { Total: 4 } && enrRoute.Lignes[0].Id == 1640002, "route de la consultation judiciaire : les lignes de la lecture");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesConsultationJud.Enrolements, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "route de la consultation judiciaire : greffe absent -> 404, sans repli");
var cjBase = await EcranConsultationJud.VueAsync(client, Greffe);
Exiger(cjBase is { Mode: "serveur", Total: 4 }
       && cjBase.Lignes[1] is { Affaire: "2026J64001", Denomination: "ENROLE ALPHA", Dossier: "2026J64001", Creation: "2026-03-02", Traitement: "2026-03-03", NbPieces: null, Anomalies: null, Xml: null }
       && cjBase.Lignes[0] is { Affaire: "R164002", Denomination: "Référence RPVA R164002", Dossier: "", Traitement: null }
       && !cjBase.Lignes.Any(l => EcranConsultationJud.Exemple().Lignes.Any(e => e.Affaire == l.Affaire)),
    "pont Consultation judiciaire branche : les enrolements de la base (aucun de la demonstration), la reference RPVA tant qu'il n'y a pas d'instance, pieces / anomalies / XML non lus (null)");
Exiger(cjBase.Lignes[1].Id == "1640001" && EcranConsultationJud.Exemple().Lignes.All(l => l.Id is null && l.Xml is not null),
    "pont Consultation judiciaire : chaque enrolement de la base porte son id (le XML se lit par lui) ; la demonstration porte son XML, sans id");
// « Visualiser le XML » (ult_ButtonvisuXML) : RPJCE_FLUX de l'enrolement, lu a la demande (PROC_CJUD.cs:437-455), en UTF-8
// (accents gardes). Jumeaux : un enrolement sans flux (null, dit) ; un enrolement absent (Existe faux, dit).
const string FluxBanc = "<demandeEnrolement><referenceDemande>R164001</referenceDemande><demandeur>Société Écluse</demandeur></demandeEnrolement>";
await Sql("ALTER TABLE v2.DEMAT_RPJC_ENR ADD RPJCE_FLUX varbinary(max) NULL;");
await Sql("UPDATE v2.DEMAT_RPJC_ENR SET RPJCE_FLUX = @flux WHERE RPJCE_ID_RPJCE = 1640001;", ("@flux", System.Text.Encoding.UTF8.GetBytes(FluxBanc)));
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    Exiger(await LectureConsultationJud.LireXmlAsync(cn, 1640001, CancellationToken.None) == new FluxEnrolementLu(1640001, true, FluxBanc) { Anomalies = AnomaliesEnrolement.SaisieNonOuverte }
           && await LectureConsultationJud.LireXmlAsync(cn, 1640002, CancellationToken.None) == new FluxEnrolementLu(1640002, true, null)
           && await LectureConsultationJud.LireXmlAsync(cn, 1649999, CancellationToken.None) == new FluxEnrolementLu(1649999, false, null),
        "consultation judiciaire, XML : le flux de l'enrolement en UTF-8 ; sans flux, null ; absent, Existe faux");
}
Exiger(await http.GetFromJsonAsync<FluxEnrolementLu>(RoutesConsultationJud.XmlPour(Greffe, 1640001), json) == new FluxEnrolementLu(1640001, true, FluxBanc) { Anomalies = AnomaliesEnrolement.SaisieNonOuverte },
    "route du XML de la consultation judiciaire : le flux de la lecture");
Exiger((await EcranConsultationJud.XmlAsync(client, Greffe, "1640001")) == new XmlConsultationJud("serveur", FluxBanc, null, AnomaliesEnrolement.SaisieNonOuverte)
       && (await EcranConsultationJud.XmlAsync(client, Greffe, "1640002")) == new XmlConsultationJud("serveur", null, EcranConsultationJud.SansFlux)
       && (await EcranConsultationJud.XmlAsync(client, Greffe, "1649999")) == new XmlConsultationJud("serveur", null, EcranConsultationJud.Disparu)
       && (await EcranConsultationJud.XmlAsync(client, Greffe, "abc")) is { Xml: null, Message: EcranConsultationJud.Disparu }
       && (await EcranConsultationJud.XmlAsync(client, GreffeAbsent, "1640001")) is { Mode: "erreur", Xml: null, Message: not null },
    "pont Consultation judiciaire, « Visualiser le XML » : le flux ; sans flux, absent ou id illisible, il le dit ; greffe absent, le motif");
// LES ANOMALIES (lot 17 du plan « RIG v3 complet ») : calculees comme RIG v2 en lisant le XML pour creer l'instance. Deux delivrances
// portent SIG1 : la V2 nomme alors la premiere VALEUR RIG retenue (D1), pas le code recu (TableRef.cs:26 puis :53).
// (Instance.CreateInstanceFromXmlRPJCEnr, Instance.cs:3568-3756 ; PROC_CJUD.cs:457-479). L'enrolement 1640005 porte un XML complet
// dont chaque partie declenche une regle de la V2 ; ses jumeaux acceptes sont dans les tables : le code affaire AS64 est parametre
// (aucune anomalie), le mandataire inactif du meme CNBF n'est pas compte, une civilite connue (M) ne dirait rien. Le flux du banc
// (1640001, sans dateHeureDemande) et un XML sans racine demandeEnrolement font « ERREUR CHARGEMENT » dans la V2
// (Instance.cs:3750-3752), qui ne l'affiche pas : sa saisie s'arrete sur l'instance nulle (PROC_CJUD.cs:462) -- l'ecran le dit ; un XML
// illisible aussi.
await Sql("""
    ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_INFOGREFFE varchar(255) NULL;
    ALTER TABLE v2.NATURE_AFFAIRE ADD R_NATUREAFFA_ISO varchar(255) NULL, R_NATUREAFFA_UTILISABLE_SAISIE bit NOT NULL DEFAULT 1,
        R_NATUREAFFA_SYNONYME varchar(16) NULL;
    CREATE TABLE v2.DELIVRANCE (R_DELIVRANCE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_DELIVRANCE_INFOGREFFE varchar(255) NULL);
    CREATE TABLE v2.EXPERIAN_CORRESP_EDI (EXPCE_TYPE varchar(20) NOT NULL, EXPCE_CODE varchar(20) NOT NULL, EXPCE_LIBELLE varchar(100) NOT NULL,
        EXPCE_UTILISABLE_SAISIE bit NOT NULL DEFAULT 1);
    CREATE TABLE v2.MANDATAIRE (MNDTR_ID_MNDTR int NOT NULL PRIMARY KEY, MNDTR_ABREGE varchar(16) NULL, MNDTR_NOM varchar(70) NULL,
        MNDTR_ACTIF bit NOT NULL, MNDTR_NUMERO_CNBF varchar(20) NULL);
    """);
await Sql("""
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_INFOGREFFE) VALUES ('CA64', 'JRCT', 'XX;AS64');
    INSERT INTO ref.Civilite (Code) SELECT x.Code FROM (VALUES ('M'), ('MME')) AS x (Code) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite AS c WHERE c.Code = x.Code);
    UPDATE ref.Civilite SET CodeInfogreffe = Code WHERE Code IN ('M', 'MME');
    INSERT INTO v2.DELIVRANCE VALUES ('D1', 'SIG1'), ('D2', 'XX;SIG1');
    INSERT INTO ref.Pays (Code, CodeInfogreffe) VALUES ('FRA', 'FR');
    INSERT INTO v2.EXPERIAN_CORRESP_EDI (EXPCE_TYPE, EXPCE_CODE, EXPCE_LIBELLE) VALUES ('FORME_JURIDIQUE_UTI', 'FJ99', 'Forme du banc');
    INSERT INTO v2.MANDATAIRE VALUES (1640301, 'MARTIN', 'MARTIN Paul', 1, 'CNBF64'), (1640302, 'DURAND', 'DURAND Pierre', 1, 'CNBF64'),
        (1640303, 'ANCIEN', 'ANCIEN Avocat', 0, 'CNBF64');
    INSERT INTO v2.DEMAT_RPJC_ENR (RPJCE_ID_RPJCE, RPJCE_DATE_CREATION, RPJCE_ETAT, RPJCE_REFERENCE_DEMANDE) VALUES (1640005, '20200101', '1', 'R164005');
    """);
const string XmlComplet = """
    <demandeEnrolement>
      <dateHeureDemande>2026-03-10T09:00:00</dateHeureDemande><referenceDemande>R164005</referenceDemande>
      <assignation><codeTypeAssignation>AS64</codeTypeAssignation><codeNatureContentieux>NC9</codeNatureContentieux></assignation>
      <demandeur>
        <demandeurPersonneMorale><denomination>ECLUSE SARL</denomination><formeJuridique>FJ99</formeJuridique></demandeurPersonneMorale>
        <avocatDemandeur><qualiteAvocat>2</qualiteAvocat>
          <avocatPersonnePhysique><nom>MARTIN</nom><prenom>Paul</prenom><numeroCnbf>CNBF64</numeroCnbf></avocatPersonnePhysique></avocatDemandeur>
        <adresseDemandeur><numeroDeVoie>3</numeroDeVoie><libelleDeVoie>rue du Banc</libelleDeVoie><codePostal>75001</codePostal><codePays>FR</codePays></adresseDemandeur>
      </demandeur>
      <defendeur>
        <defendeurPersonnePhysique><civilite>XX</civilite><nom>DUPONT</nom><prenom>Jean</prenom></defendeurPersonnePhysique>
        <codeModeSignification>SIG1</codeModeSignification>
      </defendeur>
      <audience><dateAudience>2031-04-02</dateAudience><heureAudience>09:30</heureAudience></audience>
    </demandeEnrolement>
    """;
await Sql("UPDATE v2.DEMAT_RPJC_ENR SET RPJCE_FLUX = @flux WHERE RPJCE_ID_RPJCE = 1640005;", ("@flux", System.Text.Encoding.UTF8.GetBytes(XmlComplet)));
string AnomaliesAttendues = string.Join("\r\n",
    "Pas de valeur trouvée pour la nature d'affaire infogreffe : NC9",
    "La valeur n'est pas paramétrée sous RIG pour la table FORME_JURIDIQUE_UTI et pour ce code FJ99 ( - Forme du banc)",
    "Attention, il y a plusieurs mandataires renvoyés pour le même numéro CNBF : CNBF64. Le mandataire pré saisi est le dernier mandataire saisi sous RIG.",
    "L'avocat de numero CNBF n°CNBF64 n'a pas les mêmes données que dans RIG : -  Nom dans fichier INFOGREFFE: MARTIN - Nom dans RIG : DURAND Pierre",
    "Demandeur : ECLUSE SARL Adresse non récupérée. 3 rue du Banc 75001",
    "La valeur n'est pas paramétrée sous RIG pour la table CIVILITE et pour ce code XX ( - )",
    "On a plusieurs valeurs RIG possibles pour la table DELIVRANCE Infogreffe : D1",
    "On a plusieurs valeurs RIG possibles pour la table DELIVRANCE Infogreffe : D1",
    "Aucune audience ne correspond au(x) critère(s).",
    " Date Audience : 02/04/2031 Heure audience : 09:30 Chambre :  Section : ");
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var complet = await LectureConsultationJud.LireXmlAsync(cn, 1640005, CancellationToken.None);
    var sansRacine = await AnomaliesEnrolement.CalculerAsync(cn,
        System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><autreDocument>Un autre document qu'une demande d'enrôlement</autreDocument>"),
        CancellationToken.None);
    var illisible = await AnomaliesEnrolement.CalculerAsync(cn, System.Text.Encoding.UTF8.GetBytes("<demandeEnrolement>"), CancellationToken.None);
    Exiger(complet.Anomalies == AnomaliesAttendues,
        $"consultation judiciaire, anomalies : celles de RIG v2 pour le XML complet de 1640005 -- lues :\n{complet.Anomalies}\n-- attendues :\n{AnomaliesAttendues}");
    Exiger((await LectureConsultationJud.LireXmlAsync(cn, 1640001, CancellationToken.None)).Anomalies == AnomaliesEnrolement.SaisieNonOuverte
           && sansRacine == AnomaliesEnrolement.SaisieNonOuverte
           && sansRacine.StartsWith("ERREUR CHARGEMENT : RIG v2 n'ouvre pas la saisie de cet enrôlement", StringComparison.Ordinal) && illisible is { } motif && motif.StartsWith("Le XML de l'enrôlement est illisible", StringComparison.Ordinal)
           && (await LectureConsultationJud.LireXmlAsync(cn, 1640002, CancellationToken.None)).Anomalies is null,
        $"consultation judiciaire, anomalies : un XML sans dateHeureDemande ou sans demandeEnrolement -> « ERREUR CHARGEMENT » (sans racine : {sansRacine}) ; " +
        $"illisible, il le dit ({illisible}) ; sans flux, aucune");
}
Exiger((await EcranConsultationJud.XmlAsync(client, Greffe, "1640005")) is { Anomalies: { } parPont } && parPont == AnomaliesAttendues,
    "pont Consultation judiciaire : les anomalies calculees par le serveur arrivent a l'ecran avec le XML");
Exiger((await EcranConsultationJud.VueAsync(null, null)) is { Mode: "demo", Lignes.Length: 4 }, "pont Consultation judiciaire sans serveur : la demonstration, mode « demo »");
Exiger((await EcranConsultationJud.VueAsync(client, GreffeAbsent)) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont Consultation judiciaire, greffe absent : le motif, AUCUNE ligne");

// ============================================================ 7. ACTES (LectureActes.cs, lot 6)
// « Actes » (PROC_ACTES_NUM, mode Acte) : les actes deposes depuis 2014 et jusqu'a aujourd'hui - 2 jours, hors comptes annuels,
// pas encore dans la GED (ACTDP_GUID_VIDIGED vide), OPE_RESULTAT.cs:393-431 ; criteres de ChargerDonnees (:450-541). Chaque
// refus a son jumeau retenu (1641031). Identifiants 1 641 0xx.
await Sql("""
    ALTER TABLE v2.DEMANDE ADD DMND_ID_ACTRC int NULL;
    CREATE TABLE v2.DEMAT_DCA (DMTDCA_ID_DMTDCA int NOT NULL PRIMARY KEY, DMTDCA_ID_DMND int NULL);
    INSERT INTO rcs.CategorieDepot (Code, Libelle, EstComptesAnnuels) VALUES ('A64', 'Depots actes banc', 0), ('B64', 'Comptes banc', 1), ('C64', 'Ordonnances banc', NULL);
    INSERT INTO rcs.TypeActe (Code, Synonyme, LibelleDeveloppe) VALUES ('PV64', 'PVAG', 'Proces-verbal du banc'), ('ST64', 'STAT', 'Statuts du banc');
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (1641001, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1641001, 1641001, '516410001', NULL, N'ACTES ALPHA SAS');
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
        (1641001, 1641001, 'B1', '2010B64101', '516410001', '20100101', 'C', 0, '20100101', '1', 0, 0, 0, 0, 0);
    SET IDENTITY_INSERT rcs.Dossier OFF;
    SET IDENTITY_INSERT rcs.Action ON;
    INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
        (1641011, 1641001, 1641021, 'BANCACT', '2'), (1641012, 1641001, 1641022, 'BANCACT', '2'),
        (1641013, 1641001, 1641023, 'BANCACT', '2'), (1641014, 1641001, 1641024, 'BANCACT', '2'),
        (1641015, 1641001, 1641025, 'BANCACT', '2');
    SET IDENTITY_INSERT rcs.Action OFF;
    """);
// 1641021 depose le 04/05/2020 (retenu) ; 1641022 en 2013 (sous le plancher de 2014, retrouve par son numero) ; 1641023 en
// categorie de comptes annuels ; 1641024 hier (apres « aujourd'hui - 2 jours ») ; 1641025 en 2021, son acte sans document.
await Sql("""
    SET IDENTITY_INSERT rcs.Depot ON;
    INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (1641021, 'D641021', '20200504', 'A64'), (1641022, 'D641022', '20130601', 'A64'),
        (1641023, 'D641023', '20200601', 'B64'), (1641024, 'D641024', @hier, 'A64'), (1641025, 'D641025', '20210101', 'C64');
    SET IDENTITY_INSERT rcs.Depot OFF;
    SET IDENTITY_INSERT rcs.ActeDepose ON;
    INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre, Description, DateActe, EstSansDocument, GuidDocument) VALUES
        (1641031, 1641021, 'PV64', 1, NULL, '20200430', 0, NULL),
        (1641032, 1641021, 'ST64', 2, 'Statuts mis a jour', '20200430', 0, NEWID()),
        (1641033, 1641022, 'PV64', 1, 'PV de 2013', '20130530', 0, NULL),
        (1641034, 1641023, 'PV64', 1, NULL, '20200530', 0, NULL),
        (1641035, 1641024, 'PV64', 1, NULL, @hier, 0, NULL),
        (1641036, 1641025, 'ST64', 1, NULL, '20201230', 1, NULL);
    SET IDENTITY_INSERT rcs.ActeDepose OFF;
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_ID_ACTRC) VALUES
        (1641041, 'D1641041', 'V', 0, 'DAS', 1641011);
    INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND) VALUES (1641051, 1641041);
    """, ("@hier", jour.AddDays(-1)));
RechercheActes Actes(string numero = "", string[]? abreges = null, string categorie = "", DateTime? du = null, DateTime? au = null,
                     bool sansDocument = false, int plafond = 50) => new(numero, abreges ?? [], categorie, du, au, sansDocument, plafond);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    async Task<int[]> Ids(RechercheActes r) => [.. (await LectureActes.LireAsync(cn, r, jour, CancellationToken.None)).Lignes.Select(a => a.Id)];
    var actes = await LectureActes.LireAsync(cn, Actes(), jour, CancellationToken.None);
    Exiger(actes.Total == 1 && actes.Lignes.Select(a => a.Id).SequenceEqual([1641031]),
        $"actes : seul l'acte de 2020 hors GED et hors comptes annuels (2013, GED, comptes annuels, hier, sans document ecartes) ({string.Join(",", actes.Lignes.Select(a => a.Id))})");
    Exiger(actes.Lignes[0] is { NumeroGestion: "2010B64101", NumeroDepot: "D641021", Designation: "ACTES ALPHA SAS", Categorie: "A64",
                                CategorieLibelle: "Depots actes banc", Abrege: "PVAG", Description: "Proces-verbal du banc", Demat: true, SansDocument: false }
           && actes.Lignes[0].DateDepot == new DateTime(2020, 5, 4) && actes.Lignes[0].DateActe == new DateTime(2020, 4, 30),
        "actes : designation, abrege (synonyme), description de l'abrege a defaut, demat (un flux DAS sur l'action)");
    Exiger(actes.Categories.Where(k => k.Libelle.Length > 0).Select(k => k.Code).SequenceEqual(["A64", "C64"]),   // sans libelle : un code pose par LiensDuJeu
        $"actes : les categories hors comptes annuels, par libelle ({string.Join(",", actes.Categories.Select(k => k.Code))})");
    Exiger((await Ids(Actes(numero: "D641022"))).SequenceEqual([1641033]),
        "actes : un numero leve le plancher de 2014 a 1954 (OPE_RESULTAT.cs:500-501)");
    var parGestion = await LectureActes.LireAsync(cn, Actes(numero: "2010B641"), jour, CancellationToken.None);
    Exiger(parGestion.Total == 2 && parGestion.Lignes.Select(a => a.Id).SequenceEqual([1641033, 1641031]),
        "actes : le numero de gestion LIKE %n%, depots de 2013 et 2020, par date de depot");
    var unSeul = await LectureActes.LireAsync(cn, Actes(numero: "2010B641", plafond: 1), jour, CancellationToken.None);
    Exiger(unSeul.Lignes.Length == 1 && unSeul.Total == 2, $"actes : plafond 1 -> une ligne, total 2 ({unSeul.Total})");
    Exiger((await Ids(Actes(sansDocument: true))).SequenceEqual([1641036]),
        "actes : « Lister actes non numerisables » -> EstSansDocument = 1 seuls (la case remplace la liste)");
    Exiger((await Ids(Actes(abreges: ["STAT"]))).Length == 0 && (await Ids(Actes(abreges: ["PVAG", "STAT"]))).SequenceEqual([1641031]),
        "actes : abreges coches -> Synonyme IN (...)");
    Exiger((await Ids(Actes(du: new DateTime(2020, 5, 5)))).Length == 0 && (await Ids(Actes(au: new DateTime(2020, 5, 4)))).SequenceEqual([1641031]),
        "actes : periode de depot, bornes incluses (CONVERT(date, DateDepot))");
    Exiger((await Ids(Actes(categorie: "C64"))).Length == 0 && (await Ids(Actes(categorie: "A64"))).SequenceEqual([1641031]),
        "actes : la categorie choisie filtre CategorieDepot");
}
var actesRoute = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesActes.Actes, Greffe), Actes(), json);
var actesLus = await actesRoute.Content.ReadFromJsonAsync<ActesLus>(json);
Exiger(actesLus is { Total: 1 } && actesLus.Lignes[0].Id == 1641031, "route des actes : les lignes de la lecture");
Exiger((await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesActes.Actes, GreffeAbsent), Actes(), json)).StatusCode == HttpStatusCode.NotFound,
    "route des actes : greffe absent -> 404, sans repli");
CriteresActes CritActes(bool sansDocument = false, bool anomalies = false) => new("", "", "", null, null, sansDocument, anomalies, 50);
var acBase = await EcranActes.TrouverAsync(client, Greffe, CritActes());
Exiger(acBase is { Mode: "serveur", Total: 1, Message: EcranActes.NoteBase }
       && acBase.Lignes[0] is { Rang: 1, Dossier: "2010B64101", Depot: "D641021", Denomination: "ACTES ALPHA SAS", CategorieLisible: "Depots actes banc",
                                Abrege: "PVAG", Depose: "04/05/2020", Acte: "30/04/2020", Cloture: "", Demat: true, Anomalie: "", Numerisable: true }
       && acBase.Categories.Count(c => c.Libelle is "Depots actes banc" or "Ordonnances banc") == 2,
    "pont Actes branche : les actes de la base, la note dit ce que la liste montre");
var acSansDoc = await EcranActes.TrouverAsync(client, Greffe, CritActes(sansDocument: true));
Exiger(acSansDoc.Lignes is [{ Depot: "D641025", Numerisable: false }], "pont Actes : la case « non numerisables » part a la base");
Exiger((await EcranActes.TrouverAsync(client, Greffe, CritActes(anomalies: true))) is { Mode: "serveur", Lignes.Length: 0, Message: EcranActes.NoteAnomalies },
    "pont Actes : « Avec anomalie seulement » -> aucune ligne, la note nomme le mode Bilan non lu");
Exiger((await EcranActes.TrouverAsync(null, null, CritActes())) is { Mode: "demo", Lignes.Length: > 0 }, "pont Actes sans serveur : la demonstration, mode « demo »");
Exiger((await EcranActes.TrouverAsync(client, GreffeAbsent, CritActes())) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont Actes, greffe absent : le motif, AUCUNE ligne");
// L'ecriture d'un acte (EcritureActes, lot 18, 04/12/2026) : RIG v2 regenere le Kbis du dossier de l'acte apres la modification
// (OPE_RESULTAT.cs:273, :281). Le message part UNE fois dans la file du greffe ; le jumeau refuse (deja non numerisable) n'en pose aucun.
// fix-ok: lot 18 (plan-0b5d53ce, 04/12/2026) -- cause mesuree : aucun banc n'ecrivait un acte ; EcritureActes.JouerAsync ne posait pas le message Kbis.
{
    const string acte = "1641031";
    await Sql("""
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'ACTENUM_NUMERISABLE')
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('ACTENUM_NUMERISABLE', 'ACTENUM_NUMERISABLE', 'FONC');
        IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'ACTENUM_NUMERISABLE')
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'ACTENUM_NUMERISABLE');
        UPDATE rcs.ActeDepose SET EstSansDocument = 0 WHERE Id = 1641031;
        -- Le code du greffe se lit dans commun.Reprise (BodaccV2.cs:337, CodeGreffeAsync) : sans reprise, le message est refuse (« code du greffe introuvable »).
        IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE CodeGreffe = '9217')
            INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
            ('ACTES', N'jeu du banc des ecrans principaux', '9217', 1, 1, 'reprise', N'tests\EcransMainBaseCheck\Program.cs', N'banc');
        """);
    var dossier = await Compter($"SELECT a.IdDossier FROM rcs.ActeDepose AS ad JOIN rcs.Depot AS p ON p.Id = ad.IdDepot JOIN rcs.Action AS a ON a.IdDepot = p.Id WHERE ad.Id = {acte}");
    var libelle = $"Regeneration KBIS de {dossier}";
    var kbisAvant = await Compter($"SELECT COUNT(*) FROM rec.FileMessageBatch WHERE Libelle = N'{libelle}'");
    var premier = await EcranActes.ModifierSansDocumentAsync(client, Greffe, acte, sansDocument: true);
    var kbisApres = await Compter($"SELECT COUNT(*) FROM rec.FileMessageBatch WHERE Libelle = N'{libelle}'");
    Exiger(premier.Fait && premier.Message?.Contains("message batch n°", StringComparison.Ordinal) == true && kbisApres == kbisAvant + 1,
        $"actes : l'acte {acte} rendu non numerisable pose le message « {libelle} » une fois (fait {premier.Fait} : « {premier.Message} » ; file {kbisAvant} -> {kbisApres})");
    var jumeau = await EcranActes.ModifierSansDocumentAsync(client, Greffe, acte, sansDocument: true);
    Exiger(!jumeau.Fait && await Compter($"SELECT COUNT(*) FROM rec.FileMessageBatch WHERE Libelle = N'{libelle}'") == kbisApres,
        "actes : le jumeau (deja non numerisable) refuse, sans nouveau message Kbis");
    await Sql("UPDATE rcs.ActeDepose SET EstSansDocument = 0 WHERE Id = 1641031;");
}

// ============================================================ 8. DONNEES DE L'ANCIENNE SECTION « RECHERCHE D'AFFAIRES »
// L'ecran est retire de la V3 le 03/12/2026 (conv-2336) avec ses controles ; sa preparation des donnees reste, telle quelle,
// a sa place : les tables AFFAIRE, VENTILATION et ARTICLE_UTILISE et leurs lignes, que les sections 13 a 22 lisent.
await Sql("ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL");
await Sql("""
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int NOT NULL PRIMARY KEY, AFFRE_LIBELLE varchar(255) NULL, AFFRE_DATE_CREATION datetime NULL);
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_AFFRE int NULL, VENTI_MONTANT money NULL);
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NULL);
    INSERT INTO v2.AFFAIRE VALUES (1642001, 'Immatriculation - AFF ALPHA', '20260201'), (1642002, 'Assignation - AFF BETA', '20260301'),
        (1642003, 'Autre - AFF GAMMA', '20260115');
    -- 1642001 : une demande sur le dossier RCS 1641001 (section 7), facturee ; ventile 100,00, articles 142,50 -> solde -42,50.
    -- 1642002 : une instance (role 2026J64201), une demande sans facture ; solde 0. 1642003 : rien.
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_ID_AFFRE, DMND_ID_DSRCS) VALUES
        (1642101, 'D1642101', 'V', 0, 'IMMAT', 1642001, 1641001), (1642102, 'D1642102', 'V', 0, 'CJUD', 1642002, NULL);
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES ('F1642101', 'D1642101');
    INSERT INTO v2.VENTILATION VALUES (1642301, 1642001, 60.00), (1642302, 1642001, 40.00);
    INSERT INTO v2.ARTICLE_UTILISE VALUES (1642401, 1642001, 142.50);
    INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_ID_AFFRE, INSTN_DATE_SAISINE_GREFFE)
        VALUES (1642201, '2026J64201', 'AFF BETA SARL', 'CT64', 1642002, '20260227');
    """);

// ============================================================ 9. REQUISITIONS (LectureEntreprisesRequi.cs, lot 6)
// « Réquisitions » (PROC_REQUI), la recherche des entreprises (OPE_REQUI_RECHERCHE.cs:140-256 de la branche 275) sur la requete de
// « Dossier RCS » : designation contient, SIREN egal, adresse du siege ; « Inclure les supprimes » ; limite 50..500. Identifiants
// 1 643 0xx (et le dossier 1641001 de la section 7, sans adresse).
await Sql("""
    INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('AV'), ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES
        (1643001, '12', 'RUE', 'DES BANCS', '80000', 'AMIENS'), (1643002, '4', 'AV', 'DU PARC', '80480', 'DURY');
    SET IDENTITY_INSERT rcs.Adresse OFF;
    INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('SA'), ('SARL')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (1643001, 'Morale'), (1643002, 'Physique'), (1643003, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique, IdAdresse) VALUES
        (1643001, 1643001, '516430001', NULL, N'REQUI ALPHA SARL', NULL, NULL, 'SARL', 1643001),
        (1643002, 1643002, '516430002', NULL, N'', N'BANCPP', N'Paul', NULL, 1643002),
        (1643003, 1643003, '516430003', NULL, N'REQUI RADIEE SA', NULL, NULL, 'SA', 1643001);
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
        (1643001, 1643001, 'B1', '2011B64301', '516430001', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643002, 1643002, 'A1', '2011A64302', '516430002', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643003, 1643003, 'B1', '2011B64303', '516430003', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, '20200101');
    SET IDENTITY_INSERT rcs.Dossier OFF;
    """);
// Le nombre d'inscriptions (RechercheDossier.NombreInscription, RechercheDossier.cs:127-165) a la date de fraicheur du domaine
// ENDETT (30/06/2026 ici : une inscription diffusee apres ne compte pas, meme si elle l'est avant aujourd'hui), et la procedure
// collective qui bloque le certificat de non-faillite (VerifSiPC « ENTR », OPE_REQUI_RESULTATS.cs:579-616) : chaque regle et
// son jumeau. Identifiants 1 643 1xx. L'ALTER passe seul : la colonne ajoutee n'existe pas a la compilation du meme lot SQL.
await Sql("""
    ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NOM_AFFAIRE varchar(255) NULL, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL, PRCLL_ID_NINSC int NULL,
        PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL;
    CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
    """);
await Sql("""
    INSERT INTO ref.DateTravail (Code, DateTravail, DateFraicheur) VALUES ('WBANC', '20260630', '20260630');
    SET IDENTITY_INSERT rec.TypeDemande ON;
    INSERT INTO rec.TypeDemande (Id, Reference, Niveau, CodeDateTravail, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto,
        AffichageDistribution, PrioriteGroupe, RegistreArrivee) VALUES (1643101, 'ENDETT', 1, 'WBANC', 'Endettement banc', 0, 0, 0, 0, 0, 0);
    SET IDENTITY_INSERT rec.TypeDemande OFF;
    INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('SA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (1643104, 'Morale'), (1643105, 'Morale'), (1643106, 'Morale'), (1643107, 'Morale'), (1643108, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique, IdAdresse) VALUES
        (1643104, 1643104, '516430004', NULL, N'PCBANC DEUX PC', NULL, NULL, 'SA', NULL),
        (1643105, 1643105, '516430005', NULL, N'PCBANC NON DIFFUSABLE', NULL, NULL, 'SA', NULL),
        (1643106, 1643106, '516430006', NULL, N'PCBANC CLOTURE ARRET', NULL, NULL, 'SA', NULL),
        (1643107, 1643107, '516430007', NULL, N'PCBANC ETAT N', NULL, NULL, 'SA', NULL),
        (1643108, 1643108, '516430008', NULL, N'PCBANC NON DIFFUSABLE NI', NULL, NULL, 'SA', NULL);
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
        (1643104, 1643104, 'B1', '2011B64304', '516430004', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643105, 1643105, 'B1', '2011B64305', '516430005', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643106, 1643106, 'B1', '2011B64306', '516430006', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643107, 1643107, 'B1', '2011B64307', '516430007', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL),
        (1643108, 1643108, 'B1', '2011B64308', '516430008', '20110101', 'C', 0, '20110101', '1', 0, 0, 0, 0, 0, NULL);
    SET IDENTITY_INSERT rcs.Dossier OFF;
    -- REQUI ALPHA SARL (1643001, siege 1643001) : 101 sans peremption, 102 perimee plus tard, 106 radiee APRES la fraicheur
    -- comptent (3) ; 103 diffusee apres la fraicheur, 104 perimee avant, 105 radiee avant, 107 a une autre adresse, non.
    -- PCBANC DEUX PC (1643104, sans adresse) : 108, a n'importe quelle adresse, compte (1).
    INSERT INTO rcs.TypeSurete (Code) SELECT 'PRIV' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete WHERE Code = 'PRIV');
    SET IDENTITY_INSERT rcs.Surete ON;
    INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion) VALUES
        (1643101, 'B64310101', 'PRIV', 0, '20260101', NULL, 0, '20260101'),
        (1643102, 'B64310102', 'PRIV', 0, '20260101', '20300101', 0, '20260101'),
        (1643103, 'B64310103', 'PRIV', 0, '20260101', NULL, 0, '20260801'),
        (1643104, 'B64310104', 'PRIV', 0, '20250101', '20260301', 0, '20250101'),
        (1643105, 'B64310105', 'PRIV', 0, '20260101', NULL, 0, '20260101'),
        (1643106, 'B64310106', 'PRIV', 0, '20260101', NULL, 0, '20260101'),
        (1643107, 'B64310107', 'PRIV', 0, '20260101', NULL, 0, '20260101'),
        (1643108, 'B64310108', 'PRIV', 0, '20260101', NULL, 0, '20260101');
    SET IDENTITY_INSERT rcs.Surete OFF;
    INSERT INTO jeu.PartieSurete (Id, IdEntreprise, IdSurete, IdAdresse, Qualite, Ordre) VALUES
        (1643101, 1643001, 1643101, 1643001, 'Debiteur', 1),
        (1643102, 1643001, 1643102, 1643001, 'Debiteur', 1),
        (1643103, 1643001, 1643103, 1643001, 'Debiteur', 1),
        (1643104, 1643001, 1643104, 1643001, 'Debiteur', 1),
        (1643105, 1643001, 1643105, 1643001, 'Debiteur', 1),
        (1643106, 1643001, 1643106, 1643001, 'Debiteur', 1),
        (1643107, 1643001, 1643107, 1643002, 'Debiteur', 1),
        (1643108, 1643104, 1643108, 1643001, 'Debiteur', 1);
    SET IDENTITY_INSERT rcs.FormaliteSurete ON;
    INSERT INTO rcs.FormaliteSurete (Id, IdSurete, DateEffet, Nature, Ordre) VALUES
        (1643105, 1643105, '20260501', 'Radiation', 1),
        (1643106, 1643106, '20260901', 'Radiation', 1);
    SET IDENTITY_INSERT rcs.FormaliteSurete OFF;
    -- PC : REQUI ALPHA SARL une PC diffusable (bloque) ; DEUX PC deux PC non diffusables (bloque : « 2 PC ») ; NON DIFFUSABLE
    -- sans non-inscrit, CLOTURE ARRET (arret de diffusion), ETAT N : ne bloquent pas ; NON DIFFUSABLE NI (avec non-inscrit) bloque.
    INSERT INTO v2.CODE_CLOTURE VALUES ('CLBAN', 1);
    INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_ID_RPRTR, PRCLL_NON_DIFFUSABLE, PRCLL_ID_NINSC,
        PRCLL_ETAT_PC, PRCLL_CODE_CLOTURE) VALUES
        (1643101, 1643001, '2026P64301', 1643001, 0, NULL, 'O', NULL),
        (1643102, 1643104, '2026P64302', 1643104, 1, NULL, 'O', NULL), (1643103, 1643104, '2026P64303', 1643104, 1, NULL, 'O', NULL),
        (1643104, 1643105, '2026P64304', 1643105, 1, NULL, 'O', NULL),
        (1643105, 1643106, '2026P64305', 1643106, 0, NULL, 'O', 'CLBAN'),
        (1643106, 1643107, '2026P64306', 1643107, 0, NULL, 'N', NULL),
        (1643107, 1643108, '2026P64307', 1643108, 1, 1643001, 'O', NULL);
    """);
RechercheEntreprises Requi(string raison = "", string siren = "", string numVoie = "", string adresse = "", string cp = "", string ville = "",
                           bool radies = false, int limite = 50) => new(raison, siren, numVoie, adresse, cp, ville, radies, limite);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    async Task<int[]> Ids(RechercheEntreprises r) => [.. (await LectureEntreprisesRequi.LireAsync(cn, r, CancellationToken.None)).Lignes.Select(e => e.Id)];
    Exiger((await Ids(Requi())).Length == 0, "requisitions : aucun critere cherchable, rien");
    var requi = await LectureEntreprisesRequi.LireAsync(cn, Requi(raison: "REQUI"), CancellationToken.None);
    Exiger(requi.Total == 1 && requi.Lignes is [{ Id: 1643001, Siren: "516430001", Gestion: "2011B64301", Designation: "REQUI ALPHA SARL", Personne: "PM",
                                                   FormeJuridique: "SARL", Adresse: "12 RUE DES BANCS", CodePostal: "80000", Ville: "AMIENS", Radie: false }],
        $"requisitions : la designation contient la raison sociale ; le radie ecarte, la personne physique non concernee ({string.Join(",", requi.Lignes.Select(e => e.Id))})");
    Exiger((await Ids(Requi(raison: "REQUI", radies: true))).SequenceEqual([1643001, 1643003]),
        "requisitions : « Inclure les supprimes » ajoute le radie (ordre de la designation)");
    var pp = await LectureEntreprisesRequi.LireAsync(cn, Requi(siren: "516 430 002"), CancellationToken.None);
    Exiger(pp.Lignes is [{ Id: 1643002, Designation: "BANCPP Paul", Personne: "PP" }] && (await Ids(Requi(siren: "51643000"))).Length == 0,
        "requisitions : SIREN egal, blancs retires (un SIREN partiel ne trouve rien) ; une personne physique par son nom et prenom");
    Exiger(requi.Lignes is [{ NbInscriptions: 3, ProcedureCollective: true }] && pp.Lignes is [{ NbInscriptions: 0, ProcedureCollective: false }],
        "requisitions : nombre d'inscriptions a la date de fraicheur ENDETT (3 : ni diffusee apres, ni perimee ni radiee avant, ni a "
        + $"une autre adresse) et PC diffusable qui bloque ; sans inscription ni PC : 0, aucune ({requi.Lignes.FirstOrDefault()}, {pp.Lignes.FirstOrDefault()})");
    var pcs = (await LectureEntreprisesRequi.LireAsync(cn, Requi(raison: "PCBANC"), CancellationToken.None)).Lignes
        .ToDictionary(e => e.Designation, e => (e.NbInscriptions, e.ProcedureCollective));
    Exiger(pcs.Count == 5 && pcs["PCBANC DEUX PC"] == (1, true) && pcs["PCBANC NON DIFFUSABLE"] == (0, false)
           && pcs["PCBANC CLOTURE ARRET"] == (0, false) && pcs["PCBANC ETAT N"] == (0, false) && pcs["PCBANC NON DIFFUSABLE NI"] == (0, true),
        "requisitions, VerifSiPC « ENTR » : deux PC bloquent ; une PC non diffusable sans non-inscrit, a code de cloture qui arrete la "
        + "diffusion ou a l'etat N ne bloque pas, non diffusable AVEC non-inscrit bloque ; sans adresse, les inscriptions a toute adresse ("
        + string.Join("; ", pcs.Select(kv => $"{kv.Key}={kv.Value}")) + ")");
    Exiger((await Ids(Requi(cp: "804"))).SequenceEqual([1643002]) && (await Ids(Requi(ville: "amien"))).SequenceEqual([1643001])
           && (await Ids(Requi(adresse: "BANCS", numVoie: "12"))).SequenceEqual([1643001]) && (await Ids(Requi(adresse: "BANCS", numVoie: "13"))).Length == 0,
        "requisitions : adresse du siege -- code postal commence par, ville et voie contiennent, numero de voie egal");
}
Exiger((await (await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesRequisitions.Entreprises, Greffe), Requi(raison: "REQUI"), json))
        .Content.ReadFromJsonAsync<EntreprisesLues>(json)) is { Total: 1 }, "route des requisitions : les lignes de la lecture");
Exiger((await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesRequisitions.Entreprises, GreffeAbsent), Requi(raison: "X"), json)).StatusCode == HttpStatusCode.NotFound,
    "route des requisitions : greffe absent -> 404, sans repli");
// Le moteur de recherche de RIG v2 (RechercheEntreprisesRequi.cs, lot 22 du plan-9ec7f16d) sur trois fiches -- un dirigeant personne physique, une societe dirigeante, un etablissement secondaire et son activite. Compare a RIG v2 sur la
// copie de RIG_DEV : tests/CommandesWebCheck/BaseRechercheRequi.cs.
await Sql("""
    -- Le moteur cherche aussi par le nom de la procedure collective et son representant (e65845ab) : les colonnes que la table du banc n'a pas.
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NOM_AFFAIRE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NOM_AFFAIRE varchar(250) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_RPRTR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_RPRTR int NULL;
    INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, Fonction, Patronyme, Prenoms) VALUES (1643201, 1643001, 1, 'GERAN', 'DUPONT', N'Hélène'), (1643202, 1643002, 1, 'GERAN', NULL, NULL);
    INSERT INTO jeu.DirigeantMoral (Id, Denomination) VALUES (1643202, 'HOLDING DU BANC');
    INSERT INTO jeu.Etablissement (Id, IdDossier, IdAdresse, TypeAdresse, Ordre, Enseigne) VALUES
        (1643201, 1643001, 1643001, 'SIEGE', 1, NULL), (1643202, 1643001, 1643002, 'SEC', 2, 'AU VELO DORE');
    INSERT INTO jeu.Activite (Id, IdEtablissement, ActiviteDeclaree) VALUES (1643201, 1643202, 'Réparation de cycles');
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    async Task<EntreprisesLues> Moteur(RechercheEntreprises r) => await LectureEntreprisesRequi.LireAsync(cn, r with { Moteur = true }, CancellationToken.None);
    async Task Trouve(string quoi, RechercheEntreprises r, params int[] attendus)
    {
        var lues = await Moteur(r);
        Exiger(lues.Lignes.Select(e => e.Id).SequenceEqual(attendus), $"requisitions, moteur : {quoi} ({string.Join(",", lues.Lignes.Select(e => e.Id))})");
    }
    await Trouve("les mots dans l'autre ordre", Requi(raison: "alpha requi"), 1643001);
    await Trouve("un nom d'un seul tenant", Requi(raison: "requialphasarl"), 1643001);
    await Trouve("un mot inexact, sans « Phonétique »", Requi(raison: "recky"));
    await Trouve("le meme avec « Phonétique »", Requi(raison: "recky") with { Phonetique = true }, 1643001);
    await Trouve("le debut d'un mot avec « Étendre »", Requi(raison: "requ alph") with { Etendre = true }, 1643001);
    await Trouve("un dirigeant, sans accent", Requi() with { Dirigeant = "helene dupont" }, 1643001);
    await Trouve("un dirigeant n'est pas une raison sociale", Requi(raison: "dupont"));
    await Trouve("la societe qui dirige", Requi() with { Dirigeant = "holding" }, 1643002);
    await Trouve("une enseigne d'etablissement", Requi(raison: "velo dore"), 1643001);
    await Trouve("l'adresse d'un etablissement secondaire", Requi(adresse: "PARC", cp: "80480"), 1643002, 1643001);
    await Trouve("son activite", Requi() with { Activite = "reparation" }, 1643001);
    var radie = await Moteur(Requi(raison: "requi"));
    Exiger(radie is { Total: 1, RadiesEcartes: 1 }, $"requisitions, moteur : le radie ecarte se compte ({radie.Total}, {radie.RadiesEcartes})");
    var proches = await Moteur(Requi(raison: "requi alpha", radies: true));
    Exiger(proches is { Total: 1, Suite: true } && (await Moteur(Requi(raison: "requi alpha", radies: true) with { Niveau = 2 })) is { Total: > 1, Suite: false } suivants && suivants.Lignes.Any(e => e.Id == 1643003),
        "requisitions, moteur : le dossier qui porte le plus de mots d'abord, « Approfondir » ajoute le suivant");
    var partout = await Moteur(Requi(raison: "requi alpha") with { TousEtablissements = true });
    Exiger(partout.Lignes is [{ Id: 1643001, IdAdresse: 1643001 }, { Id: 1643001, IdAdresse: 1643002, Ville: "DURY" }] && partout.Lignes[1].TypeAdresse.Length > 0,
        $"requisitions, moteur : « Tous les etablissements » ajoute une ligne par autre adresse ({string.Join(" / ", partout.Lignes.Select(e => $"{e.IdAdresse} {e.TypeAdresse} {e.Ville}"))})");
}
// La session de l'ecran, comme React la joue : un critere saisi, puis « Rechercher » (lit la base avant de ranger).
var rq = EcranRequisitions.Ouvrir();
async Task<VueRequisitions> GesteRequi(ClientServeur? serveur, string? code, string geste, object? valeur = null)
    => rq = await EcranRequisitions.AgirAsync(serveur, code, rq.Session, geste, JsonSerializer.SerializeToElement(valeur));
await GesteRequi(client, Greffe, "Critere", new { champ = "CritRaisonSociale", valeur = "REQUI" });
await GesteRequi(client, Greffe, "Rechercher");
Exiger(rq is { ModeResultats: "serveur", MessageResultats: { } motRadies, ARecherche: true, Interrompue: false }
       && rq.Trouvees is [{ Id: "1643001", Siren: "516 430 001", Gestion: "2011B64301", Designation: "REQUI ALPHA SARL", TypeAdresse: "Siège",
                            Adresse: "12 RUE DES BANCS, 80000 AMIENS", Type: "PM", Radie: false, NbInscriptions: 3 }]
       && motRadies.Contains("radié") && rq.Trouvees[0].Infobulle.Contains("Procédure collective en cours"),
    $"pont Requisitions branche : « Rechercher » lit les dossiers de la base (inscriptions et PC lues), la note compte le radie ecarte ({rq.MessageResultats})");
await GesteRequi(client, Greffe, "Critere", new { champ = "CritRaisonSociale", valeur = "" });
await GesteRequi(client, Greffe, "Critere", new { champ = "CritDirigeant", valeur = "DUPONT" });
await GesteRequi(client, Greffe, "Rechercher");
Exiger(rq is { ModeResultats: "serveur", Trouvees: [{ Id: "1643001" }] },
    "pont Requisitions : le dirigeant seul trouve son dossier");
await GesteRequi(client, GreffeAbsent, "Critere", new { champ = "CritRaisonSociale", valeur = "REQUI" });
await GesteRequi(client, GreffeAbsent, "Critere", new { champ = "CritDirigeant", valeur = "" });
await GesteRequi(client, GreffeAbsent, "Rechercher");
Exiger(rq is { ModeResultats: "erreur", MessageResultats: not null, Trouvees.Length: 0 }, "pont Requisitions, greffe absent : le motif, AUCUNE ligne");
await GesteRequi(null, null, "Critere", new { champ = "CritRaisonSociale", valeur = "AMIENS" });
await GesteRequi(null, null, "Rechercher");
Exiger(rq is { ModeResultats: "demo", Trouvees.Length: > 0 }, "pont Requisitions sans serveur : la demonstration");
EcranRequisitions.Fermer(rq.Session);

// ============================================================ 10. DOSSIERS VERROUILLES (LectureVerrous.cs, lot 9)
// « Dossiers verrouillés » (PROC_VERROUS), branche au lot 9 du plan : les demandes qui verrouillent leurs objets, la regle de
// RIG v2 (Demande.GetOldLock, Demande.cs:1290-1316 : en cours, ou etat W, I, N, ET un objet lie par DOSSIER_DEMANDE). La demande
// 1530203 du jeu des depots (en cours, liee) en fait partie : les controles portent sur les demandes 19095xx. Identifiants du
// lot 9 : 1 900 000 a 1 999 999.
await Sql("ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;");
// 1909501 en cours, liee ; 1909502 interrompue (I), liee ; 1909503 en reclamation (N), liee, tenue par « banc.moi » ; 1909506 en
// attente (W, sans libelle dans ETAT_DEMANDE), liee, « Agent.Tiers ». Jumeaux refuses : 1909504 en cours SANS objet lie (de
// 1909501), 1909505 validee, liee (de 1909502).
await Sql("""
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS,
        DMND_DATE_CREATION, DMND_NOM_UTILISATEUR) VALUES
        (1909501, 'D1909501', 'Instance - VERROU ALPHA', 'B9V01', 'Q', 1, 'MJUD', '20261101', 'agent.tiers'),
        (1909502, 'D1909502', 'Instance - VERROU BETA', 'B9V02', 'I', 0, 'MPC', '20261102', 'agent.tiers'),
        (1909503, 'D1909503', 'Instance - VERROU GAMMA', 'B9V03', 'N', 0, 'MJUD', '20261103', 'banc.moi'),
        (1909504, 'D1909504', 'Instance - VERROU SANS OBJET', 'B9V04', 'Q', 1, 'MJUD', '20261101', 'agent.tiers'),
        (1909505, 'D1909505', 'Instance - VERROU VALIDE', 'B9V05', 'V', 0, 'MJUD', '20261101', 'agent.tiers'),
        (1909506, 'D1909506', 'Instance - VERROU DELTA', NULL, 'W', 0, 'MJUD', '20261104', 'Agent.Tiers');
    INSERT INTO v2.DOSSIER_DEMANDE VALUES (1909551, 1909501, '2J', '1909601'), (1909552, 1909502, '2J', '1909602'),
        (1909553, 1909503, '2J', '1909603'), (1909555, 1909505, '2J', '1909605'), (1909556, 1909506, '2J', '1909606');
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var verrous = await LectureVerrous.LireAsync(cn, CancellationToken.None);
    var miens = verrous.Lignes.Where(v => v.Demande.StartsWith("D19095", StringComparison.Ordinal)).ToArray();
    Exiger(miens.Select(v => v.Demande).SequenceEqual(["D1909501", "D1909502", "D1909503", "D1909506"]) && verrous.Total == verrous.Lignes.Length,
        $"verrous : en cours ou W/I/N ET un objet lie, du plus ancien au plus recent ; 1909504 (sans objet) et 1909505 (validee) ecartees ({string.Join(",", miens.Select(v => v.Demande))})");
    Exiger(miens[0] is { Dossier: "B9V01", Etat: "En cours", Utilisateur: "agent.tiers", Traitement: "MJUD" } && miens[0].Creation == new DateTime(2026, 11, 1)
           && miens[1].Etat == "Interrompue" && miens[2].Etat == "Réclamation" && miens[3] is { Etat: "W", Dossier: "" },
        "verrous : « En cours » si DMND_EN_COURS, sinon le libelle de ETAT_DEMANDE (le code s'il n'en a pas) ; qui la tient : DMND_NOM_UTILISATEUR");
    var un = await LectureVerrous.LireAsync(cn, CancellationToken.None, plafond: 1);
    Exiger(un.Lignes.Length == 1 && un.Total == verrous.Total, $"verrous : plafond 1 -> une ligne, total {verrous.Total} ({un.Total})");
}
var verrousRoute = await http.GetFromJsonAsync<VerrousLus>(RoutesEcransMain.Pour(RoutesVerrous.Verrous, Greffe), json);
Exiger(verrousRoute is { Total: > 0 } && verrousRoute.Lignes.Any(v => v.Demande == "D1909503"), "route des verrous : les lignes de la lecture");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesVerrous.Verrous, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "route des verrous : greffe absent -> 404, sans repli");
var jourVerrous = new DateTime(2026, 11, 27);
var autres = await EcranVerrous.VerrouillesAsync(client, Greffe, "agent.tiers", false, jourVerrous);
var miensPont = autres.Lignes.Where(l => l.Nom.Contains("VERROU", StringComparison.Ordinal)).ToArray();
Exiger(autres.Mode == "serveur" && miensPont.Length == 1 && miensPont[0] is { Dossier: "B9V03", Utilisateur: "banc.moi", Statut: "alerte", Age: 24, Etat: "Réclamation · MJUD (D1909503)" }
       && !autres.Lignes.Any(l => EcranVerrous.Exemple("R. VILAIN", true).Lignes.Any(e => e.Dossier == l.Dossier)),
    $"pont Verrous branche : les demandes d'un AUTRE agent (« agent.tiers » ecarte, « Agent.Tiers » aussi : sans casse), aucune de la demonstration ({string.Join(",", miensPont.Select(l => l.Dossier))})");
var tous = await EcranVerrous.VerrouillesAsync(client, Greffe, "agent.tiers", true, jourVerrous);
var tousMiens = tous.Lignes.Where(l => l.Nom.Contains("VERROU", StringComparison.Ordinal)).ToArray();
Exiger(tousMiens.Select(l => l.Dossier).SequenceEqual(["B9V01", "B9V02", "B9V03", "D1909506"]) && tousMiens[0] is { Statut: "attente", Age: 26 }
       && tous.Detenteurs.Any(d => d is { Utilisateur: "agent.tiers", Nombre: 2 }),
    "pont Verrous, mes dossiers compris : les quatre ; sans numero de dossier, le numero de demande ; detenteurs par nom");
Exiger((await EcranVerrous.VerrouillesAsync(null, null, "R. VILAIN", false, jourVerrous)) is { Mode: "demo", Lignes.Length: > 0 },
    "pont Verrous sans serveur : la demonstration, mode « demo »");
Exiger((await EcranVerrous.VerrouillesAsync(client, GreffeAbsent, "R. VILAIN", false, jourVerrous)) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont Verrous, greffe absent : le motif, AUCUNE ligne");

// TRA-007 CA06 (lot 36 du plan « Reconstruction de RIG — phase 3 », 22/12/2026) : « Mon login » part de l'agent connecte, au format de
// ses demandes. RIG v2 inscrit « POSTE/login[/MOTEUR] » (Demande.MajUtilisateur, Demande.cs:608-619) : le pont reconnait l'agent a son
// login, quel que soit le poste, sans casse ; la V3 inscrit aussi « Prenom Nom » (EcritureRequisitions.cs:212), reconnu pour l'agent
// de la session. 1909503 prend le format de RIG v2 le temps du controle.
await Sql("UPDATE v2.DEMANDE SET DMND_NOM_UTILISATEUR = 'RIGAPP19/banc.moi/MOTEUR' WHERE DMND_ID_DMND = 1909503;");
string[] DossiersVerrou(VueVerrous v) => [.. v.Lignes.Where(l => l.Nom.Contains("VERROU", StringComparison.Ordinal)).Select(l => l.Dossier)];
var sansMoi = await EcranVerrous.VerrouillesAsync(client, Greffe, "BANC.MOI", false, jourVerrous);
var avecMoi = await EcranVerrous.VerrouillesAsync(client, Greffe, "BANC.MOI", true, jourVerrous);
var vuParUnTiers = await EcranVerrous.VerrouillesAsync(client, Greffe, "agent.tiers", false, jourVerrous);
Exiger(DossiersVerrou(sansMoi).SequenceEqual(["B9V01", "B9V02", "D1909506"]) && DossiersVerrou(avecMoi).SequenceEqual(["B9V01", "B9V02", "B9V03", "D1909506"])
       && vuParUnTiers.Lignes.Where(l => l.Nom.Contains("VERROU", StringComparison.Ordinal)).ToArray() is [{ Dossier: "B9V03", Utilisateur: "RIGAPP19/banc.moi/MOTEUR" }],
    $"TRA-007 CA06 (pont) : la demande inscrite « RIGAPP19/banc.moi/MOTEUR » est a « BANC.MOI » : ecartee ({string.Join(",", DossiersVerrou(sansMoi))}), " +
    "rendue par « Inclure mes propres dossiers », montree a un autre agent");
await Sql("UPDATE v2.DEMANDE SET DMND_NOM_UTILISATEUR = 'banc.moi' WHERE DMND_ID_DMND = 1909503;");

var sessionVerrous = new IdentiteAgent(StatutsIdentite.Admis, "banc.moi",
    new AgentReconnu("Banc.Moi", "MARTIN", "Paul", "PMA", "M.", "Greffe", EstAmitel: false, EstAdministrateur: false, EstAssistance: false), null, null);
Exiger(EcranVerrous.MonLoginDe(sessionVerrous) == "banc.moi" && EcranVerrous.MonLoginDe(null) == "R. VILAIN"
       && EcranVerrous.Exemple(EcranVerrous.MonLoginDe(null), false).Lignes.All(l => l.Utilisateur != "R. VILAIN"),
    "TRA-007 CA06 (pont) : « Mon login » part du compte Windows de l'agent admis ; sans agent (demonstration), la signature du compte de " +
    "depart, « R. VILAIN », dont l'Exemple ecarte les verrous");
Exiger(EcranVerrous.EstAMoi("RIGAPP19/banc.moi", "banc.moi", null) && EcranVerrous.EstAMoi("RIG v3/Banc.Moi", " banc.moi ", null)
       && EcranVerrous.EstAMoi("Paul MARTIN", "banc.moi", sessionVerrous) && EcranVerrous.EstAMoi("Paul MARTIN", "paul martin", null)
       && !EcranVerrous.EstAMoi("RIGAPP19/banc.moi2", "banc.moi", null) && !EcranVerrous.EstAMoi("Paul MARTIN", "agent.tiers", sessionVerrous)
       && !EcranVerrous.EstAMoi("Paul MARTIN", "banc.moi", null) && !EcranVerrous.EstAMoi("", "", null) && !EcranVerrous.EstAMoi("RIGAPP19/x", "", null),
    "TRA-007 CA06 (pont) : a moi = la valeur entiere, ou le login de « POSTE/login », ou le nom affiche de l'agent de la session ; pas un " +
    "autre login, pas le nom affiche d'une session absente ou d'un autre nom tape, et un « Mon login » vide n'est personne");

// ============================================================ 10 bis. LES TACHES D'UN AGENT (LectureTaches.cs, conv-2689)
// Le widget « Mes tâches du jour » de l'accueil : les demandes de l'agent de la session (DMND_ID_UTLST) qui attendent un geste. Les dates
// suivent le jour : la route compte depuis aujourd'hui. Identifiants : 1 910 000 a 1 910 099.
await Sql("ALTER TABLE v2.DEMANDE ADD DMND_DATE_MODIFICATION datetime NULL;");
// Siennes (2700001) : 01 qualifiee, 02 arrivee, 03 en cours, 04 interrompue, 05 reclamation modifiee il y a 20 jours, 06 reclamation sans
// modification, creee il y a 16 jours. Jumeaux ecartes : 07 reclamation creee il y a 40 jours mais MODIFIEE hier, 08 validee, 09 refusee,
// 10 en attente, 11 qualifiee d'il y a deux ans, 12 qualifiee d'un AUTRE agent. Sans agent : 13 et 14 ; ecartees : 15 commande web, 16 vieille.
await Sql("""
    DECLARE @j datetime = CONVERT(date, SYSDATETIME());
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_ID_UTLST,
        DMND_DATE_CREATION, DMND_DATE_MODIFICATION) VALUES
        (1910001, 'D1910001', 'TACHE QUALIFIEE', 'T01', 'Q', 0, 'DCA', 2700001, DATEADD(day, -3, @j), DATEADD(day, -1, @j)),
        (1910002, 'D1910002', 'TACHE ARRIVEE', NULL, 'A', 0, 'INCONNU', 2700001, DATEADD(day, -2, @j), NULL),
        (1910003, 'D1910003', 'TACHE EN COURS', 'T03', 'V', 1, 'IMMAT', 2700001, DATEADD(day, -1, @j), NULL),
        (1910004, 'D1910004', 'TACHE INTERROMPUE', 'T04', 'I', 0, 'IMMAT', 2700001, DATEADD(day, -60, @j), DATEADD(day, -10, @j)),
        (1910005, 'D1910005', 'TACHE RECLAMEE', 'T05', 'N', 0, 'DCA', 2700001, DATEADD(day, -90, @j), DATEADD(day, -20, @j)),
        (1910006, 'D1910006', 'TACHE RECLAMEE V3', 'T06', 'N', 0, 'DCA', 2700001, DATEADD(day, -16, @j), NULL),
        (1910007, 'D1910007', 'RECLAMEE HIER', 'T07', 'N', 0, 'DCA', 2700001, DATEADD(day, -40, @j), DATEADD(day, -1, @j)),
        (1910008, 'D1910008', 'VALIDEE', 'T08', 'V', 0, 'DCA', 2700001, DATEADD(day, -3, @j), NULL),
        (1910009, 'D1910009', 'REFUSEE', 'T09', 'O', 0, 'DCA', 2700001, DATEADD(day, -3, @j), NULL),
        (1910010, 'D1910010', 'EN ATTENTE', 'T10', 'W', 0, 'DCA', 2700001, DATEADD(day, -3, @j), NULL),
        (1910011, 'D1910011', 'OUBLIEE', 'T11', 'Q', 0, 'DCA', 2700001, DATEADD(day, -700, @j), NULL),
        (1910012, 'D1910012', 'D UN AUTRE', 'T12', 'Q', 0, 'DCA', 2700002, DATEADD(day, -3, @j), NULL),
        (1910013, 'D1910013', 'DE PERSONNE 1', 'T13', 'A', 0, 'DCA', NULL, DATEADD(day, -14, @j), NULL),
        (1910014, 'D1910014', 'DE PERSONNE 2', 'T14', 'Q', 0, NULL, NULL, DATEADD(day, -5, @j), NULL),
        (1910015, 'D1910015', 'COMMANDE WEB', NULL, 'Q', 0, 'CMD_WEB', NULL, DATEADD(day, -30, @j), NULL),
        (1910016, 'D1910016', 'VIEILLE', 'T16', 'Q', 0, 'DCA', NULL, DATEADD(day, -200, @j), NULL);
    """);
var sansAgentAvant = 0;
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    async Task<int> Compte(string sql) => Convert.ToInt32(await new SqlCommand(sql, cn).ExecuteScalarAsync());
    // Les jeux des autres controles ont leurs propres demandes sans agent : on ne juge que l'ajout.
    sansAgentAvant = await Compte("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_ID_UTLST IS NULL AND DMND_EN_COURS = 0 AND DMND_ETAT_DEMANDE IN ('A','Q') AND DMND_DATE_CREATION >= DATEADD(day, -90, CONVERT(date, SYSDATETIME())) AND ISNULL(DMND_CODE_PROSS, '') <> 'CMD_WEB' AND DMND_ID_DMND NOT BETWEEN 1910000 AND 1910099");
    var moi = await Compte("SELECT Id FROM soc.Compte WHERE IdV2 = 2700001");
    var taches = await LectureTaches.LireAsync(cn, moi, DateTime.Today, CancellationToken.None);
    var miennes = taches.Lignes.Where(l => l.Geste != GestesTache.Prendre && l.Demande.StartsWith("D19100", StringComparison.Ordinal)).ToArray();
    var dePersonne = taches.Lignes.Where(l => l.Geste == GestesTache.Prendre && l.Demande.StartsWith("D19100", StringComparison.Ordinal)).ToArray();
    Exiger(miennes.Select(l => (l.Demande, l.Geste, (int)(DateTime.Today - l.Depuis).TotalDays)).SequenceEqual([
            ("D1910005", GestesTache.Relancer, 20), ("D1910006", GestesTache.Relancer, 16), ("D1910004", GestesTache.Reprendre, 10), ("D1910001", GestesTache.Traiter, 3), ("D1910002", GestesTache.Traiter, 2), ("D1910003", GestesTache.Terminer, 1)]),
        $"taches : celles de l'agent qui attendent un geste, la plus ancienne d'abord ; une reclamation compte depuis sa derniere modification ({string.Join(",", miennes.Select(l => l.Demande + " " + l.Geste))})");
    Exiger(miennes[0] is { Nom: "TACHE RECLAMEE", Dossier: "T05", TraitementLibelle: "Depot des comptes annuels" } && miennes.Single(l => l.Demande == "D1910002") is { Dossier: "", TraitementLibelle: "INCONNU" },
        "taches : le traitement par son libelle, son code s'il n'en a pas");
    Exiger(dePersonne.Select(l => l.Demande).SequenceEqual(["D1910013", "D1910014"]) && taches.Total == miennes.Length + 2 + sansAgentAvant && taches.Lignes.SkipWhile(l => l.Geste != GestesTache.Prendre).All(l => l.Geste == GestesTache.Prendre),
        $"taches : deux demandes de personne, apres les siennes, sans la commande web ni la vieille ({taches.Total}, dont {sansAgentAvant} des autres controles)");
    var une = await LectureTaches.LireAsync(cn, moi, DateTime.Today, CancellationToken.None, plafond: 1);
    Exiger(une.Lignes.Length == 1 && une.Total == taches.Total && taches.Total == taches.Lignes.Length, $"taches : plafond 1 -> une ligne, total {taches.Total} ({une.Total})");
    Exiger((await LectureTaches.LireAsync(cn, -1, DateTime.Today, CancellationToken.None)) is { Total: > 0 } autre && autre.Lignes.All(l => l.Geste == GestesTache.Prendre), "taches : un compte sans demande n'a que celles de personne");
}
var tachesRoute = await http.GetFromJsonAsync<TachesLues>(RoutesEcransMain.Pour(RoutesTaches.Taches, Greffe), json);
Exiger(tachesRoute is not null && tachesRoute.Lignes.Any(l => l.Demande == "D1910005") && tachesRoute.Lignes.All(l => l.Demande != "D1910012"), "route des taches : celles de l'agent de la session, jamais celles d'un autre");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesTaches.Taches, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound, "route des taches : greffe absent -> 404, sans repli");
var widgets = await WidgetsAccueil.LireAsync(client, Greffe, _ => true, Agent);
Exiger(widgets.Taches is { Mode: "serveur" } && widgets.Taches.Lignes.Any(l => l is { Id: "D1910005", Gravite: 3, Numero: "T05", Repere: "20 j" }) && widgets.Taches.Lignes[^1].Detail.StartsWith("À prendre", StringComparison.Ordinal),
    "accueil branche : le widget montre les vraies taches de l'agent, puis les demandes sans agent");

// ============================================================ 11. REDACTION D'UNE DECISION (LectureRedaction.cs, lot 10)
// « Rédaction d'une décision » (PROC_REDA), branchee au lot 10 du plan : les decisions des instances des series JRCT, JRPC, JRREF
// (PROC_REDA.InitParam), sans date d'abord puis « date ou date prevue » decroissante puis id decroissant (PROC_REDA.cs:106-110) ;
// les listes par leur libelle (le code sans libelle) ; le titre des appels (AppelAffaire.TitreSimplifieREDA, :162-172) ; le
// nombre de documents VIDIGED_DJ ; les mesures (MESURE.MSINS_ID_DCJDC, titrees comme DecisionJudiciaire.cs:167-174). Aucune
// decision avant cette section : toutes sont du jeu. Identifiants du lot 10 : 2 000 000 a 2 099 999.
await Sql("""
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_TYPE_DECISION varchar(10) NULL,
        DCJDC_SENS_GENERAL varchar(5) NULL, DCJDC_RESSORT varchar(1) NULL, DCJDC_AVANT_DIRE_DROIT varchar(1) NULL, DCJDC_CONTRADICTOIRE varchar(1) NULL,
        DCJDC_EXECUTION_PROVISOIRE varchar(1) NOT NULL DEFAULT ('0'), DCJDC_DATE datetime NULL, DCJDC_DATE_PREVUE datetime NULL,
        DCJDC_DECISION_PUBLIQUE bit NOT NULL DEFAULT (0), DCJDC_DEBAT_PUBLIC bit NOT NULL DEFAULT (0),
        DCJDC_ID_APPAF_DELIBERER int NULL, DCJDC_ID_APPAF_PRONONCER int NULL, DCJDC_ETAT_REDACTION varchar(1) NULL);
    CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NOT NULL,
        R_TYPEDECISI_TYPE_MESURE_LIE varchar(5) NULL);
    CREATE TABLE v2.SENS_GENERAL (R_SENSGENERA_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_SENSGENERA_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.RESSORT (R_RESSORT_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_RESSORT_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.AVANT_DIRE_DROIT (R_AVANTDIRED_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_AVANTDIRED_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.CONTRADICTOIRE (R_CONTRADICT_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CONTRADICT_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.EXECUTION_PROVISOIRE (R_EXECUTIONP_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_EXECUTIONP_LIBELLE_ECRAN varchar(35) NOT NULL);
    CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ int NOT NULL PRIMARY KEY, VGDDJ_ID_DCJDC int NULL);
    CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_ID_DCJDC int NULL, MSINS_NUM_MESURE varchar(11) NULL, MSINS_NUM_ORDRE int NULL);
    """);
// Instances : 2000101 JRCT, 2000102 JRREF, 2000103 JRPC (acceptees) ; jumeaux refuses : 2000104 JROP, 2000105 JRPR (prevention,
// mode « PR » non repris). Decisions de 2000101 : 2000202 sans date (en tete), 2000203 date prevue seule (01/04), 2000204 et
// 2000201 meme date (06/03 : la plus grande d'abord) ; puis 2000205 (2025), 2000208 (2024). 2000206 et 2000207 : refusees.
await Sql("""
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE) VALUES ('CT10', 'JRCT'), ('RF10', 'JRREF'), ('PC10', 'JRPC'),
        ('OP10', 'JROP'), ('PR10', 'JRPR');
    INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE) VALUES
        (2000101, '2026J10101', 'REDA ALPHA - ouverture', 'CT10'), (2000102, '2025R10102', 'REDA BETA - refere', 'RF10'),
        (2000103, '2024J10103', 'REDA GAMMA - PC', 'PC10'), (2000104, '2026J10104', 'REDA OPPOSITION', 'OP10'),
        (2000105, '2026P10105', 'REDA PREVENTION', 'PR10');
    INSERT INTO v2.TYPE_DECISION VALUES ('TD10E', 'Jugement avec expertise', 'EXP'), ('TD10S', 'Jugement simple', NULL);
    INSERT INTO v2.SENS_GENERAL VALUES ('F10', 'Favorable du banc');
    INSERT INTO v2.RESSORT VALUES ('1', 'Premier ressort du banc');
    INSERT INTO v2.AVANT_DIRE_DROIT VALUES ('0', 'Non (banc)');
    INSERT INTO v2.CONTRADICTOIRE VALUES ('1', 'Contradictoire (banc)');
    INSERT INTO v2.EXECUTION_PROVISOIRE VALUES ('1', 'De droit (banc)');
    SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, TypeAudience, DateAudience, Heure, EstPublique, Chambre,
        EstNonDisponibleWeb) VALUES (2000401, 1, 'AUD', '19900220', '14:00', 1, '2', 0), (2000402, 1, 'AUD', '19900101', NULL, 1, NULL, 0); SET IDENTITY_INSERT pcol.Audience OFF;
    -- Un appel vise toujours une audience (FK_AppelAffaire_Audience, PCOL-001 ; RIG v2 l'exigeait aussi) : 2000302 est sur 2000402.
    SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdAudience, NumeroOrdre, TypeClassement) VALUES
        (2000301, 2000401, 1, 'RE'), (2000302, 2000402, 2, 'RE'), (2000303, 2000402, 3, 'RE'); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
    INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_TYPE_DECISION, DCJDC_SENS_GENERAL, DCJDC_RESSORT, DCJDC_AVANT_DIRE_DROIT,
        DCJDC_CONTRADICTOIRE, DCJDC_EXECUTION_PROVISOIRE, DCJDC_DATE, DCJDC_DATE_PREVUE, DCJDC_DECISION_PUBLIQUE, DCJDC_DEBAT_PUBLIC,
        DCJDC_ID_APPAF_DELIBERER, DCJDC_ID_APPAF_PRONONCER) VALUES
        (2000201, 2000101, 'TD10E', 'F10', '1', '0', '1', '1', '20260306', '20260305', 0, 1, 2000301, NULL),
        (2000202, 2000101, NULL, NULL, NULL, NULL, NULL, '0', NULL, NULL, 0, 0, NULL, NULL),
        (2000203, 2000101, 'TD10S', NULL, NULL, NULL, NULL, '0', NULL, '20260401', 0, 0, NULL, NULL),
        (2000204, 2000101, 'TD10S', NULL, '9', NULL, NULL, '0', '20260306', NULL, 1, 0, NULL, 2000302),
        (2000205, 2000102, 'TD10S', NULL, NULL, NULL, NULL, '0', '20250101', NULL, 0, 0, NULL, 2000303),
        (2000206, 2000104, 'TD10S', NULL, NULL, NULL, NULL, '0', '20260310', NULL, 0, 0, NULL, NULL),
        (2000207, 2000105, 'TD10S', NULL, NULL, NULL, NULL, '0', '20260310', NULL, 0, 0, NULL, NULL),
        (2000208, 2000103, 'TD10S', NULL, NULL, NULL, NULL, '0', '20240601', NULL, 0, 0, NULL, NULL);
    INSERT INTO v2.VIDIGED_DJ VALUES (2000501, 2000201), (2000502, 2000201), (2000503, 2000205), (2000504, NULL);
    INSERT INTO v2.MESURE VALUES (2000601, 2000201, '26EXP00114', 2), (2000602, 2000201, NULL, 1), (2000603, 2000206, '26EXP00999', 1);
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var reda = await LectureRedaction.LireAsync(cn, CancellationToken.None);
    Exiger(reda.Lignes.Select(d => d.Id).SequenceEqual([2000202, 2000203, 2000204, 2000201, 2000205, 2000208]) && reda.Total == 6,
        "redaction : series JRCT, JRREF, JRPC (JROP et JRPR ecartees) ; sans date d'abord, puis date ou date prevue decroissante, puis id "
        + $"decroissant ({string.Join(",", reda.Lignes.Select(d => d.Id))}, total {reda.Total})");
    var alpha = reda.Lignes.Single(d => d.Id == 2000201);
    Exiger(alpha is { Role: "2026J10101", Affaire: "REDA ALPHA - ouverture", TypeDecision: "Jugement avec expertise", SensGeneral: "Favorable du banc",
                      Ressort: "Premier ressort du banc", AvantDireDroit: "Non (banc)", Contradictoire: "Contradictoire (banc)",
                      ExecutionProvisoire: "De droit (banc)", DebatsPublics: true, DecisionPublique: false, MesureInstruction: true, Documents: 2,
                      MiseEnDelibere: "20/02/1990 14:00 - Chambre 2", Prononce: "" }
           && alpha.Date == new DateTime(2026, 3, 6) && alpha.DatePrevue == new DateTime(2026, 3, 5)
           && alpha.Mesures.SequenceEqual(["Expertise en attente de numérotation...", "Expertise n°26EXP00114"]),
        $"redaction : listes par leur libelle, cases, mesure liee au type, 2 documents en GED, appel delibere titre (date, heure, chambre), "
        + $"mesures par numero d'ordre ({alpha})");
    var sansAudience = reda.Lignes.Single(d => d.Id == 2000204);
    var sansRien = reda.Lignes.Single(d => d.Id == 2000202);
    Exiger(sansAudience is { Prononce: "01/01/1990", MiseEnDelibere: "", Ressort: "9", MesureInstruction: false, Documents: 0, Mesures.Length: 0 }
           && reda.Lignes.Single(d => d.Id == 2000205) is { Prononce: "01/01/1990", Documents: 1 }
           && sansRien is { TypeDecision: "", Ressort: "", ExecutionProvisoire: "0", MiseEnDelibere: "", Prononce: "" },
        "redaction : audience sans heure ni chambre -> la date seule (un appel sans audience n'existe plus : cle etrangere) ; code sans libelle -> le code ; "
        + "sans appel -> vide");
    await new SqlCommand("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ETAT_REDACTION = CASE DCJDC_ID_DCJDC WHEN 2000201 THEN '3' ELSE '4' END WHERE DCJDC_ID_DCJDC IN (2000201, 2000204)", cn).ExecuteNonQueryAsync();
    Exiger((await LectureRedaction.LireAsync(cn, CancellationToken.None)).Lignes.Where(l => l.ReviseARendre).Select(l => l.Id).SequenceEqual([2000201]),
        "redaction : « Imprimer la minute seule » offert a la seule decision « revise a rendre », pas a celle deja rendue");
    var redaDeux = await LectureRedaction.LireAsync(cn, CancellationToken.None, plafond: 2);
    Exiger(redaDeux.Lignes.Length == 2 && redaDeux.Total == 6, $"redaction : plafond 2 -> deux decisions, total 6 ({redaDeux.Lignes.Length}, {redaDeux.Total})");
}
var redaRoute = await http.GetFromJsonAsync<DecisionsRedactionLues>(RoutesEcransMain.Pour(RoutesRedaction.Decisions, Greffe), json);
Exiger(redaRoute is { Total: 6 } && redaRoute.Lignes.Any(d => d.Id == 2000201), "route de la redaction : les decisions de la lecture");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesRedaction.Decisions, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "route de la redaction : greffe absent -> 404, sans repli");
var redaPont = await EcranRedaction.DecisionsAsync(client, Greffe);
var exemple = EcranRedaction.Exemple();
// fix-ok: le pont perdait le total lu (Pont/EcranRedactionBase.cs construisait VueRedaction sans v.Total), l'ecran ne pouvait pas
// dire « 500 affichees sur 689 » (route de dev : total 689, 500 lignes) ; Total == 6 ci-dessous le garde.
Exiger(redaPont.Mode == "serveur" && redaPont.Decisions.Length == 6 && redaPont.Total == 6
       && redaPont.Decisions.Single(d => d.Id == 2000201) is { Numero: "2026J10101", Delibere: true, Date: "06/03/2026", DatePrevue: "05/03/2026" }
       && redaPont.Decisions.Single(d => d.Id == 2000204) is { Delibere: false, Date: "06/03/2026", DatePrevue: "" }
       && !redaPont.Decisions.Any(d => exemple.Decisions.Any(e => e.Numero == d.Numero)),
    $"pont Redaction branche : les decisions de la base (deliberee tant qu'aucun appel prononce, dates jj/mm/aaaa), leur total "
    + $"(l'ecran dit « n affichees sur total » au plafond : {redaPont.Total}), aucune de la demonstration");
Exiger((await EcranRedaction.DecisionsAsync(null, null)) is { Mode: "demo", Decisions.Length: 4 },
    "pont Redaction sans serveur : la demonstration, mode « demo »");
Exiger((await EcranRedaction.DecisionsAsync(client, GreffeAbsent)) is { Mode: "erreur", Decisions.Length: 0, Message: not null },
    "pont Redaction, greffe absent : le motif, AUCUNE decision");

// ============================================================ 12. DONNEES DE L'ANCIENNE SECTION « STATISTIQUES »
// L'ecran est retire de la V3 le 03/12/2026 (conv-2336) avec ses controles ; sa preparation des donnees reste, telle quelle,
// a sa place : les decisions, procedures collectives et codes que les sections suivantes lisent.
await Sql("""
    IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_ACTE_PROCE varchar(10) NULL;
    IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
        CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NULL);
    IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
    IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
    IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
    IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
    IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
    IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_ID_INSTN') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_INSTN int NULL;
    IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_SURVENU') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_SURVENU bit NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_EXTERIEUR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_EXTERIEUR bit NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_OUVERTURE datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_SAUVEGARDE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_SAUVEGARDE datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_CODE_SOLUTION') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_CODE_SOLUTION varchar(10) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_SOLUTION') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_SOLUTION datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_CODE_SOLUTION_2') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_CODE_SOLUTION_2 varchar(10) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_SOLUTION_2') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_SOLUTION_2 datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_REGIME_PC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_REGIME_PC varchar(2) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_CODE_CLOTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_CODE_CLOTURE varchar(5) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_CLOTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_CLOTURE datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_CODE_ACTE_PROCE varchar(10) NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_RETABL_PROF') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_RETABL_PROF datetime NULL;
    IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_TRAITEMENT_SORTIE_CRISE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_TRAITEMENT_SORTIE_CRISE datetime NULL;
    IF COL_LENGTH('v2.ETABLISSEMENT_PC', 'ETBPC_CODE_NAF') IS NULL ALTER TABLE v2.ETABLISSEMENT_PC ADD ETBPC_CODE_NAF varchar(10) NULL;
    CREATE TABLE v2.CHIFFRES_PC (CHFPC_ID_CHFPC int NOT NULL PRIMARY KEY, CHFPC_ID_PRCLL int NULL, CHFPC_SALARIES_OUVERTURE int NULL,
        CHFPC_SALARIES_PLAN int NULL, CHFPC_CHIFFRE_AFFAIRE money NULL, CHFPC_DECLARE_TOTAL money NULL, CHFPC_ACTIF_DECLARE money NULL);
    CREATE TABLE v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEACTEPR_SYNO_AMITEL varchar(10) NULL);
    -- CODE_CLOTURE est posee par la section 9 (requisitions) sans son libelle.
    IF OBJECT_ID(N'v2.CODE_CLOTURE') IS NULL CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY);
    IF COL_LENGTH('v2.CODE_CLOTURE', 'R_CODECLOTUR_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_CLOTURE ADD R_CODECLOTUR_LIBELLE_ECRAN varchar(70) NULL;
    CREATE TABLE v2.SOUS_RUBRIQUE_NAF (SRNAF_CODE varchar(10) NOT NULL PRIMARY KEY, SRNAF_LIBELLE varchar(255) NULL);
    CREATE TABLE v2.EQUIV_NAF (EQNAF_NIV_5 varchar(10) NOT NULL PRIMARY KEY, EQNAF_NIV_1 varchar(10) NULL, EQNAF_NIV_2 varchar(10) NULL,
        EQNAF_NIV_3 varchar(10) NULL, EQNAF_NIV_4 varchar(10) NULL);
    """);
await Sql("""
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('STAT_TYPE_DECISION_JUGEMENTS_INSTRUCTION', 'banc', '''JF'',''ZIND'''),
        ('STAT_TYPE_DECISION_JUGEMENTS_SIEGE', 'banc', '''JF''');
    INSERT INTO v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN)
        SELECT v, l FROM (VALUES ('9S1', 'Nature banc 9 un'), ('9S2', 'Nature banc 9 deux')) AS n (v, l)
        WHERE NOT EXISTS (SELECT 1 FROM v2.NATURE_AFFAIRE AS x WHERE x.R_NATUREAFFA_VALEUR = n.v);
    INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_DATE_ENROLEMENT, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE) VALUES
        (1911001, '1971F00001', '19710310', '40a', 'B9ASS'), (1911002, '1971J00002', '19710331', NULL, NULL),
        (1911003, '1971R00003', '19710315', NULL, NULL), (1911004, '1971J00004', '19710401', NULL, NULL),
        (1911005, '1971IP0005', '19710305', NULL, NULL), (1911006, '1971OP0006', '19700101', '9S2', NULL),
        (1911007, '1971JC0007', '19700101', '9S1', NULL), (1911008, '1970IP0008', '19700101', NULL, NULL);
    SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, TypeAudience, DateAudience, EstPublique, EstNonDisponibleWeb) VALUES
        (1911201, 1, 'B9', '19710320', 1, 0), (1911202, 1, 'B9', '19710301', 1, 0), (1911203, 1, 'B9', '19710321', 1, 0),
        (1911204, 1, 'B9', '19710322', 1, 0), (1911205, 1, 'B9', '19710402', 1, 0), (1911206, 1, 'B9', '19710325', 1, 0); SET IDENTITY_INSERT pcol.Audience OFF;
    SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdAudience, NumeroOrdre, TypeClassement) VALUES
        (1911301, 1911201, 1, 'RE'), (1911302, 1911202, 2, 'RE'), (1911303, 1911203, 3, 'RE'), (1911304, 1911204, 4, 'RE'),
        (1911305, 1911205, 5, 'RE'), (1911306, 1911206, 6, 'RE'); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
    INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_TYPE_DECISION, DCJDC_ID_APPAF_PRONONCER, DCJDC_ID_APPAF_DELIBERER,
        DCJDC_DATE, DCJDC_DATE_PREVUE) VALUES
        (1911101, 1911001, 'JF', 1911301, 1911302, NULL, NULL), (1911102, 1911002, 'JF', 1911303, 1911303, NULL, NULL),
        (1911103, 1911002, 'XX', 1911304, 1911302, NULL, NULL), (1911104, 1911001, 'JF', 1911305, 1911302, NULL, NULL),
        (1911105, 1911003, 'ORD', 1911306, 1911306, NULL, NULL), (1911106, 1911005, NULL, NULL, NULL, NULL, '19710312'),
        (1911107, 1911006, NULL, NULL, NULL, '19710303', NULL), (1911108, 1911007, NULL, NULL, NULL, '19710305', NULL);
    """);
await Sql("""
    INSERT INTO v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR, R_CODEACTEPR_SYNO_AMITEL) VALUES ('B9ASS', 'ASS'), ('B9SORP', 'SORP');
    INSERT INTO v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR, R_CODECLOTUR_LIBELLE_ECRAN) VALUES ('B9CIA', 'Insuffisance d''actif (banc 9)');
    INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_EXTERIEUR, PRCLL_DATE_OUVERTURE, PRCLL_DATE_SAUVEGARDE, PRCLL_CODE_SOLUTION,
        PRCLL_DATE_SOLUTION, PRCLL_CODE_SOLUTION_2, PRCLL_DATE_SOLUTION_2, PRCLL_REGIME_PC, PRCLL_CODE_CLOTURE, PRCLL_DATE_CLOTURE, PRCLL_CODE_ACTE_PROCE,
        PRCLL_DATE_RETABL_PROF) VALUES
        (1911401, '1971P11401', 0, '19710305', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'B9ASS', NULL),
        (1911402, '1971P11402', 0, '19701201', NULL, 'LIJI', '19710310', NULL, NULL, '5', NULL, NULL, NULL, NULL),
        (1911403, '1971P11403', 0, '19710320', '19710308', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'B9SORP', NULL),
        (1911404, '1971P11404', 1, '19710306', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'B9ASS', NULL),
        (1911405, '1971P11405', 0, '19600101', NULL, 'CS1', '19710325', 'LJ', '19710326', NULL, NULL, NULL, NULL, NULL),
        (1911406, '1971P11406', 0, '19600101', NULL, NULL, NULL, NULL, NULL, NULL, 'B9CIA', '19710331 15:00', NULL, NULL),
        (1911407, '1971P11407', 0, '19600101', NULL, NULL, NULL, NULL, NULL, NULL, 'B9CIA', '19710401', NULL, NULL),
        (1911408, '1971P11408', 0, '19500101', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '19710312'),
        (1911409, '1971P11409', 0, '19600101', NULL, NULL, NULL, NULL, NULL, NULL, 'B9CIA', '19710315', NULL, NULL);
    INSERT INTO v2.CHIFFRES_PC (CHFPC_ID_CHFPC, CHFPC_ID_PRCLL, CHFPC_SALARIES_OUVERTURE, CHFPC_SALARIES_PLAN, CHFPC_CHIFFRE_AFFAIRE, CHFPC_DECLARE_TOTAL,
        CHFPC_ACTIF_DECLARE) VALUES
        (1911501, 1911401, 10, NULL, 100.50, 2000, 500), (1911502, 1911402, 3, NULL, 800, NULL, NULL),
        (1911503, 1911403, 5, NULL, 20, 300, NULL), (1911505, 1911405, NULL, 7, NULL, NULL, NULL);
    INSERT INTO v2.ETABLISSEMENT_PC (ETBPC_ID_ETBPC, ETBPC_ID_PRCLL, ETBPC_NUM_ORDRE, ETBPC_CODE_NAF) VALUES
        (1911601, 1911401, 1, '4711A'), (1911602, 1911402, 1, 'B9ZZZ');
    INSERT INTO v2.EQUIV_NAF (EQNAF_NIV_5, EQNAF_NIV_1, EQNAF_NIV_2, EQNAF_NIV_3, EQNAF_NIV_4) VALUES ('4711A', 'G', '47', '47.1', '47.11');
    INSERT INTO v2.SOUS_RUBRIQUE_NAF (SRNAF_CODE, SRNAF_LIBELLE) VALUES ('G', 'Commerce');
    INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_CODE_EVE_PRO, EVNPR_DATE) VALUES
        (1911701, 1911001, 'DESRJ', '19710311'), (1911702, 1911005, 'ICAUSEFIN', '19710315'), (1911703, 1911005, 'IPEXECUT', '19710316'),
        (1911704, 1911008, 'IPEXECUT', '19710410');
    """);

// ============================================================ 12. GED JUDICIAIRE ET DOCUMENTS DEMATERIALISES (lot 11)
// « GED judiciaire » (PROC_GEDJUD, LectureGedJud.cs) et « Documents dématérialisés » (PROC_DOC_DEMAT, LectureDocDemat.cs),
// branches au lot 11 du plan. Placee APRES les statistiques : ses instances n'entrent dans aucun de leurs comptes. Aucun
// document VIDIGED_INDEX ni aucune piece DEMAT_CREFO_PJ avant cette section : toutes sont du jeu. Identifiants du lot 11 :
// 2 150 000 a 2 159 999. Colonnes aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 27/11/2026).
await Sql("""
    IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_LIBELLE varchar(200) NULL,
        VGIDX_DATE_RECEPTION datetime NOT NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL,
        VGIDX_COMMENTAIRE varchar(1000) NULL, VGIDX_GUID_DOCUMENT uniqueidentifier NOT NULL, VGIDX_ETAT varchar(3) NULL, VGIDX_MOTIF_REJET varchar(1000) NULL);
    IF OBJECT_ID(N'v2.VIDIGED_PARAMETRAGE') IS NULL CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM int NOT NULL PRIMARY KEY, VGPRM_CODE varchar(50) NULL,
        VGPRM_LIBELLE varchar(1000) NULL, VGPRM_TYPE varchar(50) NULL);
    IF COL_LENGTH('v2.VIDIGED_DJ', 'VGDDJ_GUID_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_DJ ADD VGDDJ_GUID_DOCUMENT uniqueidentifier NULL;
    IF COL_LENGTH('v2.VIDIGED_DJ', 'VGDDJ_NUM_ORDRE') IS NULL ALTER TABLE v2.VIDIGED_DJ ADD VGDDJ_NUM_ORDRE smallint NULL;
    IF OBJECT_ID(N'v2.DEMAT_CREFO_PJ') IS NULL CREATE TABLE v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ int NOT NULL PRIMARY KEY, DMCOPJ_ID_DMTLCF int NULL,
        DMCOPJ_ID_DMTDAS int NULL, DMCOPJ_TYPE_PJ_CREFO varchar(50) NOT NULL, DMCOPJ_NUM_ORDRE smallint NOT NULL, DMCOPJ_NOM_FICHIER varchar(128) NOT NULL,
        DMCOPJ_DATE_PIECE date NULL, DMCOPJ_SUPPRIME bit NOT NULL, DMCOPJ_ETAT_INFOGREFFE char(15) NULL);
    IF OBJECT_ID(N'v2.TYPE_PJ_CREFO') IS NULL CREATE TABLE v2.TYPE_PJ_CREFO (R_TYPEPJCREF_VALEUR varchar(50) NOT NULL PRIMARY KEY,
        R_TYPEPJCREF_LIBELLE_ECRAN varchar(100) NOT NULL, R_TYPEPJCREF_ABREGE_PIECE varchar(16) NULL);
    IF COL_LENGTH('v2.DEMAT_LIASSE_CFE', 'DMTLCF_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_LIASSE_CFE ADD DMTLCF_DATE_CREATION datetime NULL;
    IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_DATE_CREATION datetime NULL;
    """);
// GED : l'instance 2150001, la PC 2150101, la prevention 2150201, la mesure 2150301 ; deux decisions de l'instance, 2150401
// rendue le 02/06/2004 et 2150402 sans date (prevue le 10/06), liees au document 2150601 dans l'ordre 2 puis 1 (la premiere
// liee est donc 2150402 : l'ordre VGDDJ_NUM_ORDRE, pas l'identifiant). Documents, du plus recent au plus ancien : 2150605
// (audience : son identifiant), 2150603 rejete (lu : « Afficher tout » est un critere de l'ecran), 2150602 de nature sans
// libelle (le code), 2150604 « VR » sans libelle (le code), 2150601, 2150607 (instance absente de la copie : son identifiant).
// Jumeau ecarte : 2150606 sans entite (OPE_RECHERCHE_DOC.cs:375).
await Sql("""
    INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE) VALUES (2150001, '2004J00007');
    INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC) VALUES (2150101, '2004RJ0011');
    INSERT INTO v2.PREVENTION (PREVE_ID_PREVE, PREVE_NUM_PRV) VALUES (2150201, '2004PRV011');
    INSERT INTO v2.MESURE (MSINS_ID_MSINS, MSINS_NUM_MESURE) VALUES (2150301, '2004M00011');
    INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_DATE, DCJDC_DATE_PREVUE) VALUES
        (2150401, 2150001, '20040602', '20040601'), (2150402, 2150001, NULL, '20040610');
    INSERT INTO v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM, VGPRM_CODE, VGPRM_LIBELLE, VGPRM_TYPE) VALUES
        (2150501, 'ASS', 'Assignation', 'NATURE_DOC'), (2150502, 'V', 'Validé', 'ETAT'), (2150503, 'A', 'En attente', 'ETAT'),
        (2150504, 'R', 'Rejeté', 'ETAT'), (2150505, 'V', 'Nature homonyme', 'NATURE_DOC');
    INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_LIBELLE, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_ID_ENTITE, VGIDX_TYPE_ENTITE,
        VGIDX_COMMENTAIRE, VGIDX_GUID_DOCUMENT, VGIDX_ETAT, VGIDX_MOTIF_REJET) VALUES
        (2150601, 'Assignation banc', '20040601 10:00', 'ASS', 2150001, 'INSTANCE', 'piece originale', '00000000-0000-0000-0000-000002150601', 'V', NULL),
        (2150602, 'Conclusions banc', '20040603 09:00', 'XX', 2150101, 'PROCEDURE_COLLECTIVE', NULL, '00000000-0000-0000-0000-000002150602', 'A', NULL),
        (2150603, 'Rejet banc', '20040604 09:00', 'ASS', 2150201, 'PREVENTION', NULL, '00000000-0000-0000-0000-000002150603', 'R', 'Illisible'),
        (2150604, 'Mesure banc', '20040602 09:00', 'ASS', 2150301, 'MESURE', NULL, '00000000-0000-0000-0000-000002150604', 'VR', NULL),
        (2150605, 'Audience banc', '20040605 09:00', NULL, 2150999, 'AUDIENCE', NULL, '00000000-0000-0000-0000-000002150605', 'V', NULL),
        (2150606, 'Sans entite banc', '20040606 09:00', 'ASS', NULL, 'INSTANCE', NULL, '00000000-0000-0000-0000-000002150606', 'V', NULL),
        (2150607, 'Instance absente banc', '20040531 09:00', 'ASS', 2159999, 'INSTANCE', NULL, '00000000-0000-0000-0000-000002150607', 'V', NULL);
    INSERT INTO v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ, VGDDJ_ID_DCJDC, VGDDJ_GUID_DOCUMENT, VGDDJ_NUM_ORDRE) VALUES
        (2150701, 2150401, '00000000-0000-0000-0000-000002150601', 2), (2150702, 2150402, '00000000-0000-0000-0000-000002150601', 1);
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var ged = await LectureGedJud.LireAsync(cn, CancellationToken.None);
    Exiger(ged.Lignes.Select(d => d.Id).SequenceEqual([2150605, 2150603, 2150602, 2150604, 2150601, 2150607]) && ged.Total == 6,
        $"GED judiciaire : avec une entite seulement (2150606 ecarte), rejete compris, du plus recent au plus ancien ({string.Join(",", ged.Lignes.Select(d => d.Id))})");
    var parId = ged.Lignes.ToDictionary(d => d.Id);
    Exiger(parId[2150601] is { Entite: "2004J00007", TypeEntite: "Instance", Nature: "Assignation", Etat: "Validé", DecisionsLiees: 2, DateDecision: null }
           && parId[2150601].DatePrevue == new DateTime(2004, 6, 10) && parId[2150601].Commentaire == "piece originale",
        "GED : une instance, sa nature et son etat par leur libelle, deux decisions liees, la PREMIERE par VGDDJ_NUM_ORDRE (2150402, sans date)");
    Exiger(parId[2150602] is { Entite: "2004RJ0011", TypeEntite: "Procédure collective", Nature: "XX", Etat: "En attente", DecisionsLiees: 0 }
           && parId[2150603] is { Entite: "2004PRV011", Etat: "Rejeté", CodeEtat: "R", MotifRejet: "Illisible" }
           && parId[2150604] is { Entite: "2004M00011", TypeEntite: "Mesure", Etat: "VR" },
        "GED : PC, prevention, mesure par leur numero ; une nature ou un etat sans libelle garde son code ; le motif du rejet");
    Exiger(parId[2150605] is { Entite: "Audience 2150999", Nature: "" } && parId[2150607] is { Entite: "Instance 2159999" },
        "GED : une audience, ou une entite absente de la copie, garde son identifiant");
    var gedDeux = await LectureGedJud.LireAsync(cn, CancellationToken.None, plafond: 2);
    Exiger(gedDeux is { Lignes.Length: 2, Total: 6 }, "GED : au plus le plafond, et le total de la base");
}
var gedRoute = await http.GetFromJsonAsync<DocumentsGedLus>(RoutesEcransMain.Pour(RoutesGedJud.Documents, Greffe), json);
Exiger(gedRoute is { Total: 6, Lignes: [{ Id: 2150605 }, ..] }, "route GED judiciaire par le serveur : les documents de la base");
Exiger((await http.GetAsync(RoutesEcransMain.Pour(RoutesGedJud.Documents, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
    "route GED judiciaire, greffe absent du catalogue : 404");
var gedPont = await EcranGedJud.DocumentsAsync(client, Greffe);
Exiger(gedPont is { Mode: "serveur", Message: null, Total: 6 }
       && gedPont.Lignes.Single(d => d.Id == "2150601") is { Decision: "Assignation banc", Instance: "2004J00007", NbLies: 2, DateDecision: null, DatePrevue: "2004-06-10", Reception: "2004-06-01", Statut: "ok" }
       && gedPont.Lignes.Single(d => d.Id == "2150603") is { Statut: "alerte", CodeEtat: "R" }
       && gedPont.Lignes.Single(d => d.Id == "2150602") is { Statut: "attente" },
    "pont GED branche : les documents a la forme de l'ecran, dates aaaa-mm-jj, la teinte de l'etat V2 (rejete rouge, attente orange)");
Exiger((await EcranGedJud.DocumentsAsync(null, null)) is { Mode: "demo", Lignes.Length: 0 },
    "pont GED sans serveur : mode « demo », aucune ligne (l'ecran garde sa demonstration, marquee « exemple »)");
Exiger((await EcranGedJud.DocumentsAsync(client, GreffeAbsent)) is { Mode: "erreur", Lignes.Length: 0, Message: not null },
    "pont GED, greffe absent : le motif, AUCUNE ligne");

// Demat : deux liasses CFE (2150901 de la demande 2150801, dossier « B11D01», creee le 01/06/2004 ; 2150902 de la demande
// 2150802 sans numero indicatif, creee le 01/05/2004) et un DAS sans demande (2150951, cree le 01/07/2004). Pieces : 2151002
// (ordre 1, supprimee : lue) et 2151001 (ordre 2) de 2150901 ; 2151003 d'un type absent de TYPE_PJ_CREFO (le code) ; 2151004
// du DAS. Aucune piece avant cette section : les liasses des sections precedentes n'en ont pas.
await Sql("""
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS) VALUES
        (2150801, 'D2150801', 'Demat - BANC ALPHA', 'B11D01', 'V', 0, 'DOC_DEMAT'), (2150802, 'D2150802', 'Demat - BANC BETA', NULL, 'V', 0, 'DOC_DEMAT');
    INSERT INTO v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF, DMTLCF_ID_DMND, DMTLCF_DATE_CREATION) VALUES (2150901, 2150801, '20040601'), (2150902, 2150802, '20040501');
    INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_DATE_CREATION) VALUES (2150951, NULL, '20040701');
    INSERT INTO v2.TYPE_PJ_CREFO (R_TYPEPJCREF_VALEUR, R_TYPEPJCREF_LIBELLE_ECRAN, R_TYPEPJCREF_ABREGE_PIECE) VALUES
        ('PJ_KBIS_B11', 'Extrait Kbis', 'KBIS'), ('PJ_STAT_B11', 'Statuts', 'STAT');
    INSERT INTO v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ, DMCOPJ_ID_DMTLCF, DMCOPJ_ID_DMTDAS, DMCOPJ_TYPE_PJ_CREFO, DMCOPJ_NUM_ORDRE, DMCOPJ_NOM_FICHIER,
        DMCOPJ_DATE_PIECE, DMCOPJ_SUPPRIME, DMCOPJ_ETAT_INFOGREFFE) VALUES
        (2151001, 2150901, NULL, 'PJ_STAT_B11', 2, 'statuts.pdf', '20040528', 0, 'ACQ'),
        (2151002, 2150901, NULL, 'PJ_KBIS_B11', 1, 'kbis.pdf', NULL, 1, NULL),
        (2151003, 2150902, NULL, 'PJ_INCONNU_B11', 1, 'autre.pdf', '20040430', 0, NULL),
        (2151004, NULL, 2150951, 'PJ_KBIS_B11', 1, 'das.pdf', '20040630', 0, NULL);
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var demat = await LectureDocDemat.LireAsync(cn, CancellationToken.None);
    Exiger(demat.Lignes.Select(p => p.Id).SequenceEqual([2151004, 2151002, 2151001, 2151003]) && demat.Total == 4,
        $"pieces demat : de la demat la plus recemment creee a la plus ancienne, dans l'ordre DMCOPJ_NUM_ORDRE ({string.Join(",", demat.Lignes.Select(p => p.Id))})");
    var parId = demat.Lignes.ToDictionary(p => p.Id);
    Exiger(parId[2151002] is { Dossier: "B11D01", Demande: "Demat - BANC ALPHA", Demat: "Liasse CFE 2150901", Abrege: "KBIS", Libelle: "Extrait Kbis", Supprimee: true, DatePiece: null }
           && parId[2151001] is { Abrege: "STAT", Fichier: "statuts.pdf", EtatInfogreffe: "ACQ", Supprimee: false }
           && parId[2151001].DatePiece == new DateTime(2004, 5, 28),
        "pieces demat : le dossier de la demande (numero indicatif), le type par TYPE_PJ_CREFO, une piece supprimee lue ; l'etat Infogreffe sans blancs");
    Exiger(parId[2151003] is { Dossier: "D2150802", Abrege: "PJ_INCONNU_B11", Libelle: "PJ_INCONNU_B11" } && parId[2151004] is { Dossier: "DAS 2150951", Demat: "DAS 2150951" },
        "pieces demat : sans numero indicatif, le numero de demande ; sans demande, la demat ; un type inconnu garde son code");
}
var dematPont = await EcranDocDemat.PiecesAsync(client, Greffe);
Exiger(dematPont is { Mode: "serveur", Message: null, Total: 4 }
       && dematPont.Pieces.Single(p => p.Id == "2151002") is { Etat: "Supprimée", Date: "" }
       && dematPont.Pieces.Single(p => p.Id == "2151001") is { Etat: "En vigueur", Date: "2004-05-28", Dossier: "B11D01" },
    "pont Documents dematerialises branche : les pieces a la forme de l'ecran (Supprimée / En vigueur, date aaaa-mm-jj)");
Exiger((await http.GetFromJsonAsync<PiecesDematLues>(RoutesEcransMain.Pour(RoutesDocDemat.Pieces, Greffe), json)) is { Total: 4 },
    "route Documents dematerialises par le serveur : les pieces de la base");
Exiger((await EcranDocDemat.PiecesAsync(null, null)) is { Mode: "demo", Pieces.Length: 0 },
    "pont Documents dematerialises sans serveur : mode « demo », aucune piece");
Exiger((await EcranDocDemat.PiecesAsync(client, GreffeAbsent)) is { Mode: "erreur", Pieces.Length: 0, Message: not null },
    "pont Documents dematerialises, greffe absent : le motif, AUCUNE piece");

// ============================================================ 13. DONNEES DE L'ANCIENNE SECTION « COMPTABILISATION »
// L'ecran est retire de la V3 le 03/12/2026 (conv-2336) avec ses controles ; sa preparation des donnees reste, telle quelle,
// a sa place : les colonnes et lignes de FACTURE, ENCAISSEMENT et MODE_PAIEMENT que les sections 22 a 26 lisent.
await Sql("""
    IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
    IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_COMPTABILISATION datetime NULL;
    IF COL_LENGTH('v2.AFFAIRE', 'AFFRE_ID_UTLST_EN_COURS') IS NULL ALTER TABLE v2.AFFAIRE ADD AFFRE_ID_UTLST_EN_COURS int NULL;
    IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_ENCMT') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_ENCMT int NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
    IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
        CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL,
            ENCMT_MODE_PAIEMENT varchar(8) NULL, ENCMT_MONTANT money NULL, ENCMT_REMIS int NULL, ENCMT_DATE_COMPTABILISATION datetime NULL);
    -- La file NF525 que la saisie d'un encaissement remplit (SignatureNf525V2.cs ; colonnes de la copie de dev, lot 22 du plan-0b5d53ce).
    IF OBJECT_ID(N'v2.FILE_TRAITEMENT') IS NULL
        CREATE TABLE v2.FILE_TRAITEMENT (ID_FILE_TRAITEMENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ID_DOCUMENT nvarchar(25) NOT NULL,
            TABLE_SOURCE nvarchar(15) NOT NULL, DATE_CREATION datetime NOT NULL, STATUT tinyint NOT NULL, DATE_TRAITEMENT datetime NULL);
    IF OBJECT_ID(N'v2.MODE_PAIEMENT') IS NULL
        CREATE TABLE v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR varchar(8) NOT NULL PRIMARY KEY, R_MODEPAIEME_LIBELLE_ECRAN varchar(35) NOT NULL,
            R_MODEPAIEME_TYPE varchar(2) NULL);
    -- LectureEncaissements lit les modes proposés à la saisie (ParcoursCompletCheck/Sondes/JeuComptable.cs).
    IF COL_LENGTH('v2.MODE_PAIEMENT', 'R_MODEPAIEME_UTILISABLE_SAISIE') IS NULL
        ALTER TABLE v2.MODE_PAIEMENT ADD R_MODEPAIEME_UTILISABLE_SAISIE bit NULL;
    """);
await Sql("""
    UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = '19000101' WHERE FACTU_DATE_COMPTABILISATION IS NULL;
    INSERT INTO v2.MODE_PAIEMENT (R_MODEPAIEME_VALEUR, R_MODEPAIEME_LIBELLE_ECRAN, R_MODEPAIEME_TYPE, R_MODEPAIEME_UTILISABLE_SAISIE)
    SELECT v, l, t, saisie FROM (VALUES ('CH13', 'Chèque du banc', 'CH', 1), ('ES13', 'Espèces du banc', 'ES', 1),
                                        ('VI13', 'Virement du banc', 'VI', 1), ('REG', 'Régularisation', 'RG', 0)) AS m(v, l, t, saisie)
    WHERE NOT EXISTS (SELECT 1 FROM v2.MODE_PAIEMENT AS x WHERE x.R_MODEPAIEME_VALEUR = m.v);
    -- 2313001 en cours (tenue par un agent) ; 2313002 non.
    INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_LIBELLE, AFFRE_ID_UTLST_EN_COURS) VALUES
        (2313001, 'Compta - AFF ALPHA', 5), (2313002, 'Compta - AFF BETA', NULL);
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_ID_AFFRE) VALUES
        (2313101, 'D2313101', 'V', 0, 'IMMAT', 2313001), (2313102, 'D2313102', 'V', 0, 'IMMAT', 2313002),
        (2313103, 'D2313103', 'V', 0, 'IMMAT', NULL);
    -- 01/03/1971 : deux factures (100,10 + 50,05 TTC, une affaire en cours) ; jumeau ecarte F2313203 deja comptabilisee.
    -- 03/03/1971 : F2313204, sa demande SANS affaire -- jumeau ecarte : son jour n'est pas une journee (INNER JOIN AFFAIRE).
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_DATE_CREATION, FACTU_MONTANT_TTC, FACTU_DATE_COMPTABILISATION) VALUES
        ('F2313201', 'D2313101', '19710301 09:00', 100.10, NULL), ('F2313202', 'D2313102', '19710301 17:30', 50.05, NULL),
        ('F2313203', 'D2313101', '19710301 10:00', 999.99, '19710401'), ('F2313204', 'D2313103', '19710303', 12.00, NULL);
    -- 01/03/1971 : remis 77 en cheque (30,00 + 20,00) ; non remis : cheque 10,00 (un remis du meme mode le meme jour : observation),
    -- REG 5,00 (pas d'observation pour REG/PV), especes 1,23 ; jumeaux ecartes : 2313306 deja comptabilise, 2313307 sans mode.
    -- 02/03/1971 : un virement non remis 7,77, ventile sur 2313002 : la journee existe par son seul encaissement.
    -- 04/03/1971 : remis 78 (virement 8,00) SANS ventilation sur une affaire -- jumeau ecarte : son jour n'est pas une journee.
    INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_DATE_ENCAISSEMENT, ENCMT_MODE_PAIEMENT, ENCMT_MONTANT, ENCMT_REMIS, ENCMT_DATE_COMPTABILISATION) VALUES
        (2313301, '19710301 09:10', 'CH13', 30.00, 77, NULL), (2313302, '19710301 11:00', 'CH13', 20.00, 77, NULL),
        (2313303, '19710301 12:00', 'CH13', 10.00, NULL, NULL), (2313304, '19710301 12:30', 'REG', 5.00, NULL, NULL),
        (2313305, '19710301 13:00', 'ES13', 1.23, NULL, NULL), (2313306, '19710301 14:00', 'ES13', 40.00, NULL, '19710305'),
        (2313307, '19710301 15:00', NULL, 3.00, NULL, NULL), (2313308, '19710302 10:00', 'VI13', 7.77, NULL, NULL),
        (2313309, '19710304 10:00', 'VI13', 8.00, 78, NULL);
    INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_AFFRE, VENTI_MONTANT, VENTI_ID_ENCMT) VALUES
        (2313401, 2313001, 30.00, 2313301), (2313402, 2313002, 7.77, 2313308);
    """);
await Sql("INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('EXPRESSO_FIGERFACTAUTO', 'Banc EcransMainBase lot 13', '0')");
await Sql("UPDATE soc.Reglage SET Valeur = '1', AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = 'EXPRESSO_FIGERFACTAUTO'");
await Sql("""
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_DATE_CREATION, FACTU_MONTANT_TTC) VALUES ('F2313205', 'D2313999', '19710301', 1.00);
    INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_NUMERO_FACTURE) VALUES (2313501, 2313001, 'F2313205');
    """);
await Sql("DELETE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT = 2313501; DELETE FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = 'F2313205';");
await Sql("UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = NULL WHERE FACTU_DATE_COMPTABILISATION = '19000101';");

// ============================================================ 20. LOT 20 : recherche BODACC, Cloture, Archivage, Coffre-fort, Commandes web (Lot20.cs)
await new BancLot20((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, http, json, Greffe, GreffeAbsent, jour).JouerAsync();

// ============================================================ 25. LOT 25 : Clôture, « Convocations à imprimer » (mode 3 de RIG v2, Lot25.cs)
await new BancLot25((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, http, json, Greffe, GreffeAbsent, jour).JouerAsync();

// Les sections 21 et 22 (lot 12) viennent APRES celles des lots 13 et 20 : la Comptabilisation (section 13) lit TOUS les encaissements
// non comptabilises de la base, les lignes du lot 12 la fausseraient ; leurs ajouts de colonnes sont donc conditionnels.
// ============================================================ 21. DONNEES DE L'ANCIENNE SECTION « GESTION DES BANQUES »
// L'ecran est retire de la V3 le 03/12/2026 (conv-2336) avec ses controles ; sa preparation des donnees reste, telle quelle,
// a sa place : les tables BANQUE et MODE_PAIEMENT_BANQUE, que l'encaissement de la section 22 lit.
await Sql("""
    CREATE TABLE v2.BANQUE (BANQU_ID_BANQU int NOT NULL PRIMARY KEY, BANQU_CODE varchar(10) NOT NULL, BANQU_NOM varchar(100) NOT NULL,
        BANQU_LIGNE_ADRESSE varchar(255) NULL, BANQU_SUITE_ADRESSE varchar(255) NULL, BANQU_CODE_POSTAL varchar(32) NULL,
        BANQU_LOCALITE_POSTALE varchar(255) NULL, BANQU_COMPTE varchar(8) NULL, BANQU_JOURNAL varchar(8) NULL, BANQU_POUR_LC bit NULL,
        BANQU_LC_COMPTEUR bigint NULL, BANQU_LC_MODELE varchar(60) NULL, BANQU_POUR_LC_NOTIF bit NULL, BANQU_POUR_LC_FOUR bit NULL);
    CREATE TABLE v2.MODE_PAIEMENT_BANQUE (MODBQ_ID_MODBQ int NOT NULL PRIMARY KEY, MODBQ_MODE_PAIEMENT varchar(8) NOT NULL, MODBQ_ID_BANQU int NOT NULL);
    -- 2201902 avant 2201901 a l'insertion : l'ordre lu est celui de la cle, pas de l'insertion ni du code (« ZZ » avant « AA »).
    INSERT INTO v2.BANQUE VALUES
        (2201902, 'AA12', 'BANQUE SANS MODE', NULL, NULL, NULL, NULL, '512200', NULL, 0, NULL, NULL, 0, 0),
        (2201901, 'ZZ12', 'BANQUE DU BANC 12', '1 rue du Banc', 'Batiment B', '80000', 'AMIENS', '512100', 'BQ1', 1, 42, 'LC_BANC', 1, 0);
    -- les modes de 2201901 dans l'ordre du code (VIR insere avant CHQ) ; un mode d'une autre banque ne lui est pas compte.
    INSERT INTO v2.MODE_PAIEMENT_BANQUE VALUES (2201951, 'VIR', 2201901), (2201952, 'CHQ', 2201901), (2201953, 'ESP', 2201903);
    """);

// ============================================================ 22. ENCAISSEMENTS ET FACTURES D'UN DOSSIER (lot 12)
// « Encaissements » (PROC_ENCAISS) et « Factures » (PROC_FACTURE) ouverts pour un dossier, branches au lot 12 : l'encaissement que
// RIG v2 prepare pour les factures (PROC_ENCAISS.cs:89-111 : une ventilation par couple affaire et client, au montant
// -Affaire.GetSolde(client), un couple au solde nul ecarte ; payeur = client de la premiere facture) et la demande que la facture
// reprend (sa premiere, le client de sa facture, son solde Client.SoldeClient). Le dossier 2026B12001 par son numero de gestion RCS,
// L12DOS02 par le numero indicatif de sa demande. Identifiants du lot 12 : 2 200 000 a 2 299 999.
// Les articles de la facture (objection du juge, lot 12 : ils venaient du tarif ecrit dans l'ecran) : ceux de SA facture
// (Facture.cs:988-990) ; L12DOS03, une demande sans facture mais tarifee : le client de son premier article tarife et TOUS les
// articles non factures de l'affaire pour lui (PROC_FACTURE.cs:393-397, ArticleUtilise.cs:224-225) ; L12DOS04, ni l'un ni l'autre :
// la facture vide. Colonnes de v2.ARTICLE_UTILISE aux types de RIG v2 (RigDatabase/dbo/Tables/ARTICLE_UTILISE.sql).
await Sql("""
    IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUM_DEMANDE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUM_DEMANDE varchar(11) NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_CLIEN') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_CLIEN int NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_CODE_ARTICLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_CODE_ARTICLE varchar(32) NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_LIBELLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_LIBELLE varchar(512) NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_QUANTITE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_QUANTITE smallint NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_PRIX_UHT') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_PRIX_UHT money NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_TAUX_TVA') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_TAUX_TVA real NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_BODACC') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_BODACC money NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_INPI') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_INPI money NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_AUTRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_AUTRE money NULL;
    IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_COMMENTAIRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_COMMENTAIRE varchar(8000) NULL;
    IF COL_LENGTH('v2.VENTILATION', 'VENTI_ID_CLIEN') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_ID_CLIEN int NULL;
    IF COL_LENGTH('v2.VENTILATION', 'VENTI_DATE_VENTILATION') IS NULL ALTER TABLE v2.VENTILATION ADD VENTI_DATE_VENTILATION datetime NULL;
    IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
        CREATE TABLE v2.CLIENT_SOLDE (CLISO_ID_CLISO int IDENTITY PRIMARY KEY, CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL,
            CLISO_ID_CLIEN int NOT NULL, CLISO_ID_UTLST int NOT NULL);
    """);
await Sql("""
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (2201201, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (2201201, 2201201, '522012001', NULL, N'ENCAISSEMENT ALPHA SAS');
    SET IDENTITY_INSERT rcs.Identite OFF;
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
        (2201201, 2201201, 'B1', '2026B12001', '522012001', '20260101', 'C', 0, '20260101', '1', 0, 0, 0, 0, 0);
    SET IDENTITY_INSERT rcs.Dossier OFF;
    SET IDENTITY_INSERT rec.Client ON;
    INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, EstComptePc, EstCompteWeb) VALUES
        (2201301, 'L12ENC', '411L12ENC', 'CLIENT ENC A', '', 'C', '', 0, 0), (2201302, 'L12ENB', '411L12ENB', 'CLIENT ENC B', '', 'C', '', 0, 0);
    SET IDENTITY_INSERT rec.Client OFF;
    -- l'adresse par defaut d'abord ; une seconde adresse, pas par defaut, n'est pas lue
    INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, ParDefaut) VALUES
        (2201301, '9 rue Secondaire', '80100', 'ABBEVILLE', 0), (2201301, '1 rue Enc', '80000', 'AMIENS', 1);
    INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_LIBELLE, AFFRE_DATE_CREATION) VALUES (2201101, 'Affaire enc A', '20260101'), (2201102, 'Affaire enc B', '20260101');
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_ID_AFFRE) VALUES
        (2201001, 2201201, 'D12E001', 'Encaissement - ALPHA', NULL, 'V', 0, 2201101),
        (2201002, NULL, 'D12E002', 'Encaissement - BETA', 'L12DOS02', 'V', 0, 2201102);
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_DATE_CREATION, FACTU_MONTANT_TTC) VALUES
        ('F12E101', 'D12E001', 2201301, DATEADD(DAY, -10, CAST(GETDATE() AS date)), 150.00),
        ('F12E102', 'D12E001', 2201302, DATEADD(DAY, -10, CAST(GETDATE() AS date)), 40.00),
        ('F12E103', 'D12E002', 2201302, DATEADD(DAY, -10, CAST(GETDATE() AS date)), 60.00);
    -- deux articles sur F12E101 : sa facture ne compte qu'UNE fois dans Affaire.GetSolde(client) (« distinct », Affaire.cs:302)
    INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_NUMERO_FACTURE) VALUES
        (2201401, 2201101, 150.00, 'F12E101'), (2201404, 2201101, 0.00, 'F12E101'), (2201402, 2201101, 40.00, 'F12E102'), (2201403, 2201102, 60.00, 'F12E103');
    -- 2201301 a deja paye 7,50 ; 2201302 a solde l'affaire A (son couple est a 0 : ecarte)
    INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_AFFRE, VENTI_MONTANT, VENTI_ID_CLIEN, VENTI_DATE_VENTILATION) VALUES
        (2201501, 2201101, 7.50, 2201301, DATEADD(DAY, -5, CAST(GETDATE() AS date))), (2201502, 2201101, 40.00, 2201302, DATEADD(DAY, -5, CAST(GETDATE() AS date)));
    -- 2201302 a un solde valide il y a 30 jours (-5,00) : Client.SoldeClient part de lui
    INSERT INTO v2.CLIENT_SOLDE (CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST) VALUES (DATEADD(DAY, -30, CAST(GETDATE() AS date)), -5.00, 2201302, 1);
    -- le detail des articles (colonnes NOT NULL de RIG v2 remplies) : TTC = PUHT x (1 + TVA) x quantite + debours (36,75 x 1,2 + 105,90 = 150,00)
    UPDATE v2.ARTICLE_UTILISE SET ARTUT_CODE_ARTICLE = 'IMM01', ARTUT_LIBELLE = 'Immatriculation societe', ARTUT_QUANTITE = 1, ARTUT_PRIX_UHT = 36.75,
        ARTUT_TAUX_TVA = 20, ARTUT_MONTANT_BODACC = 105.90, ARTUT_NUM_DEMANDE = 'D12E001', ARTUT_ID_CLIEN = 2201301 WHERE ARTUT_ID_ARTUT = 2201401;
    UPDATE v2.ARTICLE_UTILISE SET ARTUT_CODE_ARTICLE = 'LIBRE', ARTUT_LIBELLE = 'Article libre', ARTUT_QUANTITE = 1, ARTUT_PRIX_UHT = 0,
        ARTUT_TAUX_TVA = 20, ARTUT_COMMENTAIRE = 'Mention gratuite', ARTUT_NUM_DEMANDE = 'D12E001', ARTUT_ID_CLIEN = 2201301 WHERE ARTUT_ID_ARTUT = 2201404;
    UPDATE v2.ARTICLE_UTILISE SET ARTUT_CODE_ARTICLE = 'MOD02', ARTUT_LIBELLE = 'Modification statutaire', ARTUT_QUANTITE = 1, ARTUT_PRIX_UHT = 33.33,
        ARTUT_TAUX_TVA = 20, ARTUT_NUM_DEMANDE = 'D12E001', ARTUT_ID_CLIEN = 2201302 WHERE ARTUT_ID_ARTUT = 2201402;
    UPDATE v2.ARTICLE_UTILISE SET ARTUT_CODE_ARTICLE = 'INP04', ARTUT_LIBELLE = 'Transmission INPI', ARTUT_QUANTITE = 2, ARTUT_PRIX_UHT = 12.50,
        ARTUT_TAUX_TVA = 20, ARTUT_MONTANT_INPI = 30.00, ARTUT_NUM_DEMANDE = 'D12E002', ARTUT_ID_CLIEN = 2201302 WHERE ARTUT_ID_ARTUT = 2201403;
    -- L12DOS03 : demande D12E003 sans facture, tarifee. 2201405 (D12E003, client 2201302) donne le client ; 2201406 (une autre demande de
    -- la meme affaire, meme client, non facturee) en est aussi ; 2201407 (autre client) et 2201408 (deja facture) n'en sont pas.
    -- L12DOS04 : demande D12E004 sans affaire, ni facture ni tarification.
    INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_LIBELLE, AFFRE_DATE_CREATION) VALUES (2201103, 'Affaire tarifee', '20260101');
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_ID_AFFRE) VALUES
        (2201003, NULL, 'D12E003', 'Tarification - GAMMA', 'L12DOS03', 'V', 0, 2201103),
        (2201004, NULL, 'D12E004', 'Sans facture - DELTA', 'L12DOS04', 'V', 0, NULL);
    INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_NUMERO_FACTURE, ARTUT_NUM_DEMANDE, ARTUT_ID_CLIEN,
        ARTUT_CODE_ARTICLE, ARTUT_LIBELLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC, ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_COMMENTAIRE) VALUES
        (2201408, 2201103, 9.00, 'F12E199', 'D12E003', 2201302, 'DIV05', 'Deja facture', 1, 7.50, 20, NULL, NULL, NULL, NULL),
        (2201406, 2201103, 12.00, NULL, 'D12E099', 2201302, 'DIV05', 'Frais divers', 1, 10.00, 20, NULL, NULL, NULL, 'Autre demande'),
        (2201405, 2201103, 30.01, '', 'D12E003', 2201302, 'DEP03', 'Depot des comptes annuels', 3, 8.00, 20, NULL, NULL, 1.21, NULL),
        (2201407, 2201103, 99.00, NULL, 'D12E003', 2201301, 'IMM01', 'Autre client', 1, 82.50, 20, NULL, NULL, NULL, NULL);
    """);
// L12DOS05 (lot 11 du plan « copie de dev enrichie », 01/12/2026) : la synthese que RIG v2 ouvre sur une facture EMISE
// (Facture.GetSynthesisTab(false), Facture.cs:1091-1236 ; « Total encaissements », OPE_ENCAISS_GLOBAL.RefreshMontantEncaissement).
// Affaire 2201104, facture F12E105 (D12E005, client 2201304, 13,39) ; une AUTRE facture du meme client sur l'affaire, F12E106 (D12E006,
// 10,00), au debit ; F12E107 (D12E007, autre client 2201305, 99,00) n'en est pas. Credit : 7,50 du client et 2,50 du client d'attente
// (2201303, compte 99999999) ; 5,00 de l'autre client et 1,00 du client sur l'affaire 2201105 n'en sont pas. Clients neufs : les soldes
// des clients des sections ci-dessus ne bougent pas. fix-ok: rouge mesure le 01/12/2026 avant la lecture d'Encaisse et AutresFactures
// (LectureFactures.cs) : « (0 ; 0) » sur les trois lignes ci-dessous ; l'ecran disait « reste a encaisser 13,39 € » de 26-022834 reglee.
await Sql("""
    SET IDENTITY_INSERT rec.Client ON;
    INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, EstComptePc, EstCompteWeb) VALUES
        (2201303, 'ATTENTE', '99999999', 'CLIENT ATTENTE', '', 'C', '', 0, 0), (2201304, 'L12SYN', '411L12SYN', 'CLIENT SYNTHESE', '', 'C', '', 0, 0),
        (2201305, 'L12AUT', '411L12AUT', 'CLIENT AUTRE', '', 'C', '', 0, 0);
    SET IDENTITY_INSERT rec.Client OFF;
    INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_LIBELLE, AFFRE_DATE_CREATION) VALUES (2201104, 'Affaire synthese', '20260101'), (2201105, 'Affaire voisine', '20260101');
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_ID_AFFRE) VALUES
        (2201005, NULL, 'D12E005', 'Synthese - EPSILON', 'L12DOS05', 'V', 0, 2201104),
        (2201006, NULL, 'D12E006', 'Synthese - seconde facture', NULL, 'V', 0, 2201104),
        (2201007, NULL, 'D12E007', 'Synthese - autre client', NULL, 'V', 0, 2201104);
    INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_DATE_CREATION, FACTU_MONTANT_TTC) VALUES
        ('F12E105', 'D12E005', 2201304, DATEADD(DAY, -3, CAST(GETDATE() AS date)), 13.39),
        ('F12E106', 'D12E006', 2201304, DATEADD(DAY, -2, CAST(GETDATE() AS date)), 10.00),
        ('F12E107', 'D12E007', 2201305, DATEADD(DAY, -2, CAST(GETDATE() AS date)), 99.00);
    INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_AFFRE, VENTI_MONTANT, VENTI_ID_CLIEN, VENTI_DATE_VENTILATION) VALUES
        (2201503, 2201104, 7.50, 2201304, DATEADD(DAY, -1, CAST(GETDATE() AS date))), (2201504, 2201104, 2.50, 2201303, DATEADD(DAY, -1, CAST(GETDATE() AS date))),
        (2201505, 2201104, 5.00, 2201305, DATEADD(DAY, -1, CAST(GETDATE() AS date))), (2201506, 2201105, 1.00, 2201304, DATEADD(DAY, -1, CAST(GETDATE() AS date)));
    """);
await using (var cn = new SqlConnection(greffe.Connexion))
{
    await cn.OpenAsync();
    var alpha = await LectureEncaissements.LireAsync(cn, "2026B12001", DateTime.Now, CancellationToken.None);
    Exiger(alpha.Modes.Any(m => m.Code == "CH13") && !alpha.Modes.Any(m => m.Code == "REG"),
        "encaissement : seuls les modes utilisables à la saisie sont proposés");
    Exiger(alpha is { Payeur: "CLIENT ENC A", Montant: 142.50m } && alpha.Factures.SequenceEqual(["F12E101", "F12E102"]) && alpha.Ventilations.Length == 1
           && alpha.Ventilations[0] is { IdAffaire: 2201101, Affaire: "Affaire enc A", IdClient: 2201301, Abrege: "L12ENC", Montant: 142.50m, SoldeAffaire: -142.50m, SoldeClient: -142.50m },
        $"encaissement du dossier 2026B12001 (numero de gestion) : une ventilation de 142,50 (7,50 - 150,00, la facture comptee une fois) ; le couple de 2201302 a 0 ecarte ; payeur = client de la premiere facture ({alpha.Montant} ; {alpha.Ventilations.Length})");
    var beta = await LectureEncaissements.LireAsync(cn, "L12DOS02", DateTime.Now, CancellationToken.None);
    Exiger(beta is { Payeur: "CLIENT ENC B", Montant: 60.00m } && beta.Ventilations.Single() is { IdAffaire: 2201102, IdClient: 2201302, SoldeAffaire: -60.00m, SoldeClient: -65.00m },
        $"encaissement du dossier L12DOS02 (numero indicatif) : 60,00 ; solde client depuis son solde valide : -5 + 40 - 100 = -65,00 ({beta.Ventilations.SingleOrDefault()?.SoldeClient})");
    Exiger((await LectureEncaissements.LireAsync(cn, "L12AUCUN", DateTime.Now, CancellationToken.None)) is { Payeur: "", Montant: 0m, Ventilations.Length: 0 },
        "encaissement d'un dossier sans facture : vide (le mode « libre » de RIG v2)");
    var demandeAlpha = await LectureFactures.LireAsync(cn, "2026B12001", DateTime.Now, CancellationToken.None);
    Exiger(demandeAlpha is { Numero: "D12E001", Abrege: "L12ENC", Nom: "CLIENT ENC A", Adresse: "1 rue Enc 80000 AMIENS", Solde: -142.50m },
        $"demande du dossier 2026B12001 : la premiere, le client de sa premiere facture, son adresse PAR DEFAUT, son solde ({demandeAlpha?.Adresse} ; {demandeAlpha?.Solde})");
    Exiger((await LectureFactures.LireAsync(cn, "L12DOS02", DateTime.Now, CancellationToken.None)) is { Numero: "D12E002", Abrege: "L12ENB", Adresse: "", Solde: -65.00m }
           && await LectureFactures.LireAsync(cn, "L12AUCUN", DateTime.Now, CancellationToken.None) is null,
        "demande du dossier L12DOS02 : son client sans adresse ; un dossier sans demande : aucune");
    // Le dossier ouvert par son NUMERO D'AFFAIRE (Encaissements / Factures recoivent ce numero) : les factures et la demande de CETTE affaire, comme RIG v2 encaisse les factures de
    // l'affaire ouverte. Mesure le 29/11/2026 sur les donnees de dev (lot 7 du plan « copie de dev enrichie ») : l'affaire 5505041,
    // due de 13,40, ouvrait un encaissement « solde nul ». Le jumeau : un numero d'affaire sans demande ne lit rien.
    var parAffaire = await LectureEncaissements.LireAsync(cn, "2201102", DateTime.Now, CancellationToken.None);
    Exiger(parAffaire is { Payeur: "CLIENT ENC B", Montant: 60.00m } && parAffaire.Factures.SequenceEqual(["F12E103"])
           && parAffaire.Ventilations.SingleOrDefault() is { IdAffaire: 2201102, IdClient: 2201302, SoldeAffaire: -60.00m }
           && await LectureEncaissements.LireAsync(cn, "2209999", DateTime.Now, CancellationToken.None) is { Montant: 0m, Ventilations.Length: 0 },
        $"encaissement du dossier 2201102 (numero d'affaire) : les factures de ses demandes, 60,00 ; un numero d'affaire sans demande : vide ({parAffaire.Montant} ; {parAffaire.Ventilations.Length})");
    Exiger((await LectureFactures.LireAsync(cn, "2201102", DateTime.Now, CancellationToken.None)) is { Numero: "D12E002", Abrege: "L12ENB", Facture: "F12E103" }
           && await LectureFactures.LireAsync(cn, "2209999", DateTime.Now, CancellationToken.None) is null,
        "demande du dossier 2201102 (numero d'affaire) : la premiere demande de l'affaire et sa facture ; un numero d'affaire sans demande : aucune");
    // Les articles : ceux de SA facture, montants exacts tels qu'en base (aucun recalcul), par ARTUT_ID_ARTUT.
    Exiger(demandeAlpha is { Facture: "F12E101", Articles: [
               { Id: 2201401, Code: "IMM01", Libelle: "Immatriculation societe", Quantite: 1, PrixUht: 36.75m, TauxTva: 20m, Bodacc: 105.90m, Inpi: 0m, Autre: 0m, Ttc: 150.00m, Commentaire: "" },
               { Id: 2201404, Code: "LIBRE", Quantite: 1, Ttc: 0.00m, Commentaire: "Mention gratuite" }] },
        $"articles de la facture F12E101 : les deux siens, pas ceux de F12E102 ({demandeAlpha?.Facture} ; {string.Join(",", demandeAlpha?.Articles?.Select(a => a.Id) ?? [])})");
    var gamma = await LectureFactures.LireAsync(cn, "L12DOS03", DateTime.Now, CancellationToken.None);
    Exiger(gamma is { Numero: "D12E003", Abrege: "L12ENB", Facture: "", Articles: [
               { Id: 2201405, Code: "DEP03", Quantite: 3, PrixUht: 8.00m, Autre: 1.21m, Ttc: 30.01m },
               { Id: 2201406, Code: "DIV05", Ttc: 12.00m, Commentaire: "Autre demande" }] },
        $"demande tarifee L12DOS03 : le client de son premier article tarife (2201302), tous ses articles non factures de l'affaire ; ni l'autre client ni le facture ({gamma?.Abrege} ; {string.Join(",", gamma?.Articles?.Select(a => a.Id) ?? [])})");
    Exiger((await LectureFactures.LireAsync(cn, "L12DOS04", DateTime.Now, CancellationToken.None)) is { Numero: "D12E004", Abrege: "", Solde: null, Facture: "", Articles: [] },
        "demande sans facture ni tarification (L12DOS04) : la facture vide de RIG v2, sans client ni article");
    // La synthese de RIG v2. Entrees qui feraient echouer ces lignes si la lecture etait fausse : la ventilation du client d'attente
    // (2,50, comptee), celles de l'autre client (5,00) et de l'autre affaire (1,00), ecartees ; F12E106 au debit, F12E107 non.
    var synthese = await LectureFactures.LireAsync(cn, "L12DOS05", DateTime.Now, CancellationToken.None);
    Exiger(synthese is { Numero: "D12E005", Abrege: "L12SYN", Facture: "F12E105", Encaisse: 10.00m, AutresFactures: 10.00m },
        $"facture emise F12E105 (L12DOS05) : credit 7,50 du client + 2,50 du client d'attente, l'autre client et l'autre affaire ecartes ; debit des AUTRES factures du client sur l'affaire 10,00 ({synthese?.Encaisse} ; {synthese?.AutresFactures})");
    Exiger(demandeAlpha is { Encaisse: 7.50m, AutresFactures: 0m }
           && await LectureFactures.LireAsync(cn, "L12DOS03", DateTime.Now, CancellationToken.None) is { Facture: "", Encaisse: 0m, AutresFactures: 0m }
           && await LectureFactures.LireAsync(cn, "L12DOS04", DateTime.Now, CancellationToken.None) is { Encaisse: 0m, AutresFactures: 0m },
        $"synthese : F12E101 credit 7,50 (les 40,00 de l'autre client ecartes), aucune autre facture du client ; une demande tarifee sans ventilation, une facture vide : 0 ({demandeAlpha?.Encaisse} ; {demandeAlpha?.AutresFactures})");
}
Exiger((await http.GetFromJsonAsync<EncaissementDeDepart>(RoutesEcransMain.Pour(RoutesEncaissements.Depart, Greffe).Replace("{dossier}", "2026B12001"), json)) is { Montant: 142.50m },
    "route de l'encaissement d'un dossier : la lecture");
Exiger((await http.GetFromJsonAsync<DemandeDuDossierLue>(RoutesEcransMain.Pour(RoutesFactures.Demande, Greffe).Replace("{dossier}", "L12AUCUN"), json)) is { Demande: null },
    "route de la demande d'un dossier : sans demande, une reponse lisible (Demande vide), pas un corps vide");
var encPont = await EcranEncaissements.DepartAsync(client, Greffe, "2026B12001");
Exiger(encPont is { Mode: "serveur", Payeur: "CLIENT ENC A", Montant: 14250 }
       && encPont.Ventilations.Single() is { Identifiant: "2201101/2201301", IdAffaire: 2201101, IdClient: 2201301,
           Affaire: "2201101 — Affaire enc A", Montant: 14250, SoldeAffaire: 14250, SoldeClient: 14250 },
    "pont Encaissements branche : centimes, soldes DUS positifs (la convention de l'ecran)");
Exiger((await EcranEncaissements.DepartAsync(client, Greffe, null)) is { Mode: "serveur", Ventilations.Length: 0, Montant: 0 }
       && (await EcranEncaissements.DepartAsync(null, null, "2026B12001")) is { Mode: "demo", Ventilations.Length: 0 }
       && (await EcranEncaissements.DepartAsync(client, GreffeAbsent, "2026B12001")) is { Mode: "erreur", Ventilations.Length: 0, Message: not null },
    "pont Encaissements : depuis l'accueil, un encaissement vide ; sans serveur, la demonstration ; greffe absent, le motif et rien");
Exiger((await EcranFactures.DemandeDeAsync(client, Greffe, "2026B12001")) is { Mode: "serveur", Numero: "D12E001", Client: "L12ENC", Solde: 142.50m,
                                                                               Facture: "F12E101", Articles: [{ Ttc: 150.00m }, { Ttc: 0.00m }] }
       && (await EcranFactures.DemandeDeAsync(client, Greffe, "L12AUCUN")) is { Mode: "serveur", Numero: "", Client: "", Articles: [] }
       && (await EcranFactures.DemandeDeAsync(client, GreffeAbsent, "2026B12001")) is { Mode: "erreur", Numero: "", Client: "", Message: not null, Articles: [] },
    "pont Factures branche : la demande, le client et les articles de la base, solde du positif ; sans demande, une facture vide (jamais la demonstration) ; greffe absent, le motif et rien");
Exiger((await EcranFactures.DemandeDeAsync(client, Greffe, "L12DOS05")) is { Mode: "serveur", Facture: "F12E105", Encaisse: 10.00m, AutresFactures: 10.00m },
    "pont Factures branche : la synthese de RIG v2 d'une facture emise (deja encaisse, autres factures du client sur l'affaire) passe a l'ecran");
Exiger((await EcranFactures.DemandeDeAsync(client, Greffe, null)) is { Mode: "serveur", Numero: "", Articles: [] }
       && (await EcranFactures.DemandeDeAsync(client, null, null)) is { Mode: "sans-greffe", Articles: null or [] }
       && await EcranFactures.DemandeDeAsync(null, null, null) is null
       && (await EcranFactures.DemandeDeAsync(null, null, "004182")) is { Mode: "demo", Articles: null },
    "pont Factures depuis l'accueil : avec un serveur, la facture vide de RIG v2 ; sans greffe, le motif ; sans serveur, la demonstration (null, et des articles null sur un dossier)");
Exiger(EcranFactures.DateDuJour(client, new DateTime(2026, 11, 27)) == "2026-11-27" && EcranFactures.DateDuJour(null, new DateTime(2026, 11, 27)) != "2026-11-27",
    "date du jour : celle du poste avec un serveur, celle de la demonstration sans");

// ============================================================ 23. LOT 14 : Acteurs, Clients, Fiche client (Lot14.cs)
// Apres toutes les autres : ses lignes s'ajoutent aux tables qu'elles lisent (JUGE, FACTURE, VENTILATION…), et ses lectures les
// reconnaissent par leur numero.
await new BancLot14((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, http, json, Greffe, GreffeAbsent).JouerAsync();

// ============================================================ 25. PARCOURS COMPLET, LOT 7 : gestes Arrivee, Demandes, Commandes web (ParcoursLot7.cs)
// Apres Lot20.cs (COMMANDE_WEB) et les sections 1a-1b (DEMANDE, MODE_ARRIVEE, ARRIVEE) : ses lignes s'y ajoutent, lues par leur numero.
await new BancParcoursLot7((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, http, json, Greffe, jour).JouerAsync();

// ============================================================ 26. PARCOURS COMPLET, LOT 16 : le certificat de depot (ParcoursLot16.cs)
// Apres la section 4 (INSTANCE, CODE_AFFAIRE, CODE_EVE_PRO) et la section 25 (DEMANDE) : une instance JROP a elle, gardee pour la capture.
await new BancParcoursLot16((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, Greffe, jour).JouerAsync();

// ============================================================ 33. LES MAINS DE JARVITEL SUR LES ECRANS FAITS MAIN (Jarvitel.cs, lot 6 du plan-a1f4ec4b)
// Apres la section 25 (ParcoursLot7.cs : COMMANDE, LIGNE_EDITION, compteurs ARRD et DMD, mode L7N hors saisie) et la section 9 (dossiers REQUI).
await new BancJarvitelMains(Exiger, greffe.Connexion, client, Greffe, Agent, racine, jour).JouerAsync();

// ============================================================ 27. PARAMETRES : le scanner de l'agent (Scanners.cs, demande du 09/12/2026)
// Identifiants : a partir de 2 600 000 ; la table SCANNER est creee ici si la base ne l'a pas.
// Section E (10/12/2026) : le choix ecrit dans la fiche RIG v2 de l'agent, sur une base V2 jetable que le catalogue designe.
await new BancScanners((sql, p) => Sql(sql, p), Exiger, greffe.Connexion, client, http, json, Greffe, GreffeAbsent,
                       (sql, p) => Executer(commune.Connexion, sql, p), Agent).JouerAsync();

// ============================================================ 28. PARAMETRES : la recherche sur le reseau (RechercheReseau.cs, 10/12/2026), sans base.
await new BancRechercheReseau(Exiger).JouerAsync();

// ============================================================ 30. LA PAGE D'UN DOSSIER RCS (Dossier.cs, plan-000b8029 lot 3), sur une base a elle.
await new BancDossier(Exiger, racine, commune.Connexion, client, http, json, Agent).JouerAsync();

// ============================================================ 31. SES INFORMATIONS (InformationsDossier.cs, plan-000b8029 lot 4), sur une base a elles.
await new BancInformations(Exiger, racine, commune.Connexion, client, http, json, Agent).JouerAsync();
// ============================================================ 32. LES PIECES D'UN DOSSIER RCS (PiecesDossier.cs, plan-000b8029 lot 5), sur une base a elles.
await BancPieces.JouerAsync(Exiger, racine, commune.Connexion, client, http, json, Agent);

// ============================================================ 29. L'ACCUEIL : les comptes des alertes (Alertes.cs, plan-000b8029), sur une base a lui.
await new BancAlertes(Exiger, racine, commune.Connexion, client, http, json, Agent).JouerAsync();

// BASES GARDEES pour une preuve a l'ecran (meme regle que tests/EcransGeneresBaseCheck/Program.cs, lot 12) : avec RIGV3_BANC_GARDER =
// <fichier>, le banc ecrit dans ce fichier sa base commune, son greffe et son agent, puis attend que ce fichier disparaisse. Un serveur
// lance a part sur cette base commune (ConnectionStrings__RigV3) sert alors a l'application les lignes des sections ci-dessus (une
// facture et ses articles, un encaissement, aux montants que le banc vient de controler). Le fichier supprime, le banc
// s'arrete (code 3) et SUPPRIME ses bases (await using). Sans la variable : rien ne change.
// fix-ok: pas un correctif a l'aveugle -- les retouches du lot 12 sur ce banc sont quatre AJOUTS (banques, encaissements et factures
// d'un dossier, articles de la facture, ce mode), chacun vert ici et rouge sur son defaut reinjecte (modes non filtres : 2 echecs,
// couple a solde nul garde : 1, client tarife non filtre : 1) ; seule correction : l'adresse d'un client est rec.ClientAdresse
// (FichesV3.cs:158, CLIENT_ADRESSE), pas rcs.Adresse.
if (Environment.GetEnvironmentVariable("RIGV3_BANC_GARDER") is { Length: > 0 } garde)
{
    await File.WriteAllTextAsync(garde, $"commune={commune.Nom}\ngreffe={Greffe}\nbase={greffe.Nom}\nagent={Agent}\nechecs={echecs.Count}\n");
    Console.WriteLine($"Bases gardees pour une preuve a l'ecran (commune {commune.Nom}, {echecs.Count} echec(s)) : supprimer {garde} pour les rendre.");
    while (File.Exists(garde)) await Task.Delay(1000);
    return 3;
}

Console.WriteLine();
if (echecs.Count == 0) { Console.WriteLine("Ecrans faits main branches sur la base : VERT."); return 0; }
Console.WriteLine(echecs.Count + " echec(s) : " + string.Join(" | ", echecs));
return 1;
}
catch (Exception e)
{
    // Pas avalee : le banc est rouge et la cause s'affiche (meme regle que SocleGreffesCheck et NumerotationV2Check).
    // fix-ok: une exception qui SORTAIT de Main figeait le processus au lieu de l'arreter. Mesure du 21/12/2026 (plan-1a31064e, lot 3) :
    // le DROP DATABASE de la base des alertes depasse ses 30 s (Base/BaseJetable.cs:148, SqlException « delai d'execution expire »),
    // l'exception remonte BancAlertes.JouerAsync (Alertes.cs:117, await using) et Main, les bases du greffe et la commune sont supprimees,
    // puis le runtime (.NET 10.0.13) ne termine jamais : fil principal arrete dans la repartition de l'exception non rattrapee
    // (EH.DispatchEx / RhpSfiNext, mode cooperatif), fil du GC d'arriere-plan a 100 % d'un coeur, dotnet-stack sans reponse.
    // 17 min ainsi a 12:20 (passage tests.ps1 de conv-3028). Reproduit sur un SQL jetable, ce DROP retenu 40 s : sortie du banc capturee
    // par PowerShell comme dans tests.ps1, 3 passages figes sur 3 ; sortie vers des fichiers, 2 plantages sur 2 (code 0xE0434352).
    // Rattrapee ici : 3 passages sur 3 finissent a l'instant du delai depasse, code 1, cause affichee.
    Exiger(false, $"le banc s'est arrete : {e.GetType().Name} : {e.Message}");
    Console.WriteLine(e);
    Console.WriteLine();
    Console.WriteLine(echecs.Count + " echec(s) : " + string.Join(" | ", echecs));
    return 1;
}
