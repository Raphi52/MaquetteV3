using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Accueil;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc de L'ACCUEIL DE L'AGENT (lot 3 du plan-78e3a1ea, 18/12/2026). Le carnet (R\carnet\socle-transverse.json, exploitation.json) n'est pas sur
// ce poste : les criteres « CAxx » cites ici sont deduits des sources de RIG v2 et numerotes par le lot (docs/reconstruction/transverse-accueil.md,
// « a recaler sur le carnet »). Chaque controle cite le sien ; chaque refus a son jumeau accepte (meme borne, autre cote).
//   0. les bases jetables (une commune, une de greffe), le greffe au catalogue, trois agents, le jeu de RIG v2 ;
//   1. TRA-003 : le tableau de bord du jour (ChiffresDuGreffe), par la lecture, la route et le pont ;
//   2. TRA-018 : les alertes adressees a l'agent (AlertesDesAgents) : recevoir, lire, acquitter, au journal ;
//   3. TRA-019 : le menu (ce que l'agent peut ouvrir) ;
//   4. EXP-013 : le calcul de fond des alertes de chaque greffe (CalculAlertesGreffes) et la route qui les sert.
// Il lui faut le SQL Server de developpement : « docker compose up -d » a la racine du depot.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var jour = DateTime.Today;
var maintenant = DateTime.Now;

// ============================================================ 0. LES BASES, LE GREFFE, LES AGENTS, LE JEU

await using var commune = await BaseJetable.CreerAsync("AccueilCommune");
await using var greffe = await BaseJetable.CreerAsync("AccueilGreffe");
await using var autre = await BaseJetable.CreerAsync("AccueilAutre");
await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
await Migrateur.AppliquerAsync(autre.Connexion, Path.Combine(racine, "Base", "migrations"));
const string Greffe = "9301", GreffeAutre = "9302", GreffeMuet = "9303", GreffeSansBase = "9304", GreffeAbsent = "9399";
const string Agent = "banc.accueil", Collegue = "banc.collegue", Chef = "banc.chef", Etranger = "banc.etranger";
const int AgentV2 = 7831001, CollegueV2 = 7831002, ChefV2 = 7831003;

async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    await cmd.ExecuteNonQueryAsync();
}
Task Sql(string sql, params (string Nom, object? Valeur)[] p) => Executer(greffe.Connexion, sql, p);
async Task<object?> Valeur(string sql, params (string Nom, object? Valeur)[] p)
{
    await using var cn = new SqlConnection(greffe.Connexion);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn);
    foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}
async Task<int> Journal() => Convert.ToInt32(await Valeur("SELECT COUNT(*) FROM soc.Journal WHERE Famille = 'alerte-agent'"));

// Le catalogue : le greffe du banc et un autre (bases V3 creees), un greffe dont la base ne repond pas, un greffe sans base V3.
var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
authentification.Remove("Data Source");
foreach (var (code, nomBase, creee) in new[] { (Greffe, greffe.Nom, true), (GreffeAutre, autre.Nom, true),
             (GreffeMuet, $"{BaseJetable.Prefixe}inexistante_{Guid.NewGuid():N}", true), (GreffeSansBase, $"{BaseJetable.Prefixe}pas_encore_{Guid.NewGuid():N}", false) })
    await Executer(commune.Connexion,
        "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
        "VALUES (@c, @n, @s, @v2, @v3, CASE WHEN @creee = 1 THEN SYSDATETIME() END, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
        ("@c", code), ("@n", $"Greffe {code} du banc"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase), ("@creee", creee ? 1 : 0));

// Trois agents : l'agent (service RCS), un collegue, le chef de greffe (service CDG, a qui RIG v2 montre les chiffres de tous).
await Sql("""
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'RCS', N'Registre'), (@g, 'CDG', N'Chef de greffe');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc de l''accueil');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @av2, @a, 'ACCUEIL', 'Agent', 'BACCUEIL', 'M.', @g, Id, 0 FROM soc.Service WHERE Abrege = 'RCS';
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @cv2, @c, 'COLLEGUE', 'Marie', 'BCOLLEG', 'Mme', @g, Id, 0 FROM soc.Service WHERE Abrege = 'RCS';
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @hv2, @h, 'CHEF', 'Greffe', 'BCHEF', 'M.', @g, Id, 0 FROM soc.Service WHERE Abrege = 'CDG';
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
    """, ("@g", Greffe), ("@a", Agent), ("@c", Collegue), ("@h", Chef), ("@av2", AgentV2), ("@cv2", CollegueV2), ("@hv2", ChefV2));

// Les tables de RIG v2 lues : les colonnes lues, aux types de RIG_DEV (copie de dev, lue le 18/12/2026).
await Sql("""
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_DSRCS int NULL, DMND_ID_ACTRC int NULL, DMND_ID_INSCR int NULL,
        DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL,
        DMND_DATE_CREATION datetime NULL);
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL, LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NULL, LRPGN_HEURE_FIN datetime NULL);
    """);

// ---- Le tableau de bord (TRA-003). « compte » : la ligne que la jauge compte ; un jumeau ne s'en ecarte que par ce que dit son commentaire.
var h9 = jour.AddHours(9);
await LiensDuJeu.PoserAsync(greffe.Connexion, () => Sql("""
    SET IDENTITY_INSERT rcs.Dossier ON;
    INSERT INTO rcs.Dossier (Id, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    VALUES (7830900, 'B1', '2026B07830', '783090000', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0);
    SET IDENTITY_INSERT rcs.Dossier OFF;
    SET IDENTITY_INSERT rcs.PassageCfe ON;
    INSERT INTO rcs.PassageCfe (Id, CentreFormalites) VALUES (7830401, 'G'), (7830402, 'G');
    SET IDENTITY_INSERT rcs.PassageCfe OFF;
    SET IDENTITY_INSERT rcs.Action ON;
    INSERT INTO rcs.Action (Id, IdInscriptionRegistre, IdDepot, IdPassageCfe, CodeProcessus, EtatAction) VALUES
        (7830101, 7830201, NULL, NULL, 'B1', '2'), (7830102, 7830202, NULL, NULL, 'B1', '2'), (7830103, 7830203, NULL, NULL, 'B1', '2'),
        (7830104, NULL, NULL, 7830401, 'M2', '2'), (7830105, NULL, NULL, 7830402, 'M2', '2'), (7830106, NULL, NULL, NULL, 'M2', '2'),
        (7830107, 7830207, NULL, NULL, 'B1', '2'),
        (7830110, NULL, 7830310, NULL, 'SDCA', '2'), (7830111, NULL, 7830311, NULL, 'SDCA', '2');
    SET IDENTITY_INSERT rcs.Action OFF;
    INSERT INTO rcs.TypeSurete (Code) SELECT 'N' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete WHERE Code = 'N');
    SET IDENTITY_INSERT rcs.Surete ON;
    INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, EstRenouvelable, DateDiffusion) VALUES (7830520, '2026N07830', 'N', 0, '20260101', 0, '20260101');
    SET IDENTITY_INSERT rcs.Surete OFF;
    SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
    INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (7830201, '0', 'M', '20260101'), (7830202, '0', 'M', '20260101'), (7830203, '0', 'M', '20260101'), (7830207, '0', 'M', '20260101');
    SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
    SET IDENTITY_INSERT rcs.Depot ON;
    INSERT INTO rcs.Depot (Id, CategorieDepot, NumeroDepot, DateDepot) VALUES (7830310, 'b', '0', '20260101'), (7830311, 'a', '0', '20260101');
    SET IDENTITY_INSERT rcs.Depot OFF;
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_ACTRC, DMND_ID_INSCR, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION) VALUES
        (7830001, 7830101, NULL, 'D7830001', 'ALPHA', 'V', 'B1', '20200101'),          -- formalite de l'agent, validee aujourd'hui : compte
        (7830002, 7830102, NULL, 'D7830002', 'BETA', 'V', 'B1', '20200101'),           -- formalite du collegue : compte pour le greffe
        (7830003, 7830103, NULL, 'D7830003', 'GAMMA', 'V', 'B1', '20200101'),          -- validee HIER : jumeau ecarte
        (7830004, 7830104, NULL, 'D7830004', 'DELTA', 'N', 'M2', '20200101'),          -- reclamee aujourd'hui par l'agent, passage CFE : compte
        (7830005, 7830105, NULL, 'D7830005', 'EPSILON', 'O', 'M2', '20200101'),        -- refusee aujourd'hui par le collegue, passage CFE : compte
        (7830006, 7830106, NULL, 'D7830006', 'ZETA', 'N', 'M2', '20200101'),           -- reclamee sans passage CFE : jumeau ecarte
        (7830007, 7830107, NULL, 'D7830007', 'ETA', 'V', 'M2', '20200101'),            -- traitement different de son action : jumeau ecarte
        (7830010, 7830110, NULL, 'D7830010', 'DCA B', 'V', 'SDCA', '20200101'),        -- DCA, depot de categorie b : compte
        (7830011, 7830111, NULL, 'D7830011', 'DCA A', 'V', 'SDCA', '20200101'),        -- depot de categorie a : jumeau ecarte
        (7830012, NULL, NULL, 'D7830012', 'DCADEMAT', 'N', 'DCADEMAT', '20200101'),    -- DCA reclame aujourd'hui par l'agent
        (7830013, NULL, NULL, 'D7830013', 'DCA REFUS', 'O', 'DCA', '20200101'),        -- DCA refuse aujourd'hui par le collegue
        (7830020, NULL, 7830520, 'D7830020', 'INSCR', 'V', 'INSNA', '20200101'),       -- inscription « ins_% », sortie DEUX fois : compte deux fois
        (7830021, NULL, 7830520, 'D7830021', 'RENOUV', 'V', 'REN', '20200101'),        -- renouvellement : compte
        (7830022, NULL, 7830520, 'D7830022', 'INS', 'V', 'INS', '20200101'),           -- « INS » n'a pas le caractere de « ins_% » : jumeau ecarte
        (7830030, NULL, 7830520, 'D7830030', 'RADI', 'V', 'RADI', '20200101'),         -- radiation du collegue : compte pour le greffe
        (7830031, NULL, 7830520, 'D7830031', 'ARAD', 'V', 'ARAD', '20200101'),         -- ne commence pas par « rad » : jumeau ecarte
        (7830040, NULL, NULL, 'D7830040', 'REQUI', 'V', 'requi', '20200101'),          -- requisition : compte
        (7830041, NULL, NULL, 'D7830041', 'REQUIS', 'V', 'REQUIS', '20200101');        -- autre traitement : jumeau ecarte
    INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_HEURE_FIN) VALUES
        (7830001, @a, 'v', @h9), (7830002, @c, 'v', @h9), (7830003, @a, 'v', @hier), (7830004, @a, 'n', @h9), (7830005, @c, 'o', @h9),
        (7830006, @a, 'n', @h9), (7830007, @a, 'v', @h9), (7830010, @a, 'v', @h9), (7830011, @a, 'v', @h9), (7830012, @a, 'n', @h9),
        (7830013, @c, 'o', @h9), (7830020, @a, 'v', @h9), (7830020, @a, 'v', @h10), (7830021, @a, 'v', @h9), (7830022, @a, 'v', @h9),
        (7830030, @c, 'v', @h9), (7830031, @a, 'v', @h9), (7830040, @a, 'v', @h9), (7830041, @a, 'v', @h9);
    -- Les hauts des jauges : celui des formalites de l'agent est regle, celui de ses DCA n'est pas un entier (ignore), les autres manquent.
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('MAXVALUE_ONLYUSER_GRAPH_RCS', 'Jauge RCS agent', '30'), ('MAXVALUE_ONLYUSER_GRAPH_DCA', 'Jauge DCA agent', 'abc');
    -- Les demandes a traiter : hors delai (8 et 30 jours), a la borne (7 jours, pas encore), recentes, et les jumeaux ecartes.
    INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION) VALUES
        (7830601, NULL, 'D7830601', 'HUIT JOURS', 'A', 'B1', @j8),                -- hors delai
        (7830602, NULL, 'D7830602', 'SEPT JOURS', 'Q', 'B1', @j7),                -- a la borne : a traiter, pas hors delai
        (7830603, 7830900, 'D7830603', 'TRENTE JOURS', 'I', 'M2', @j30),          -- hors delai, la plus ancienne ; son dossier
        (7830604, NULL, 'D7830604', 'QUATRE-VINGT-ONZE', 'W', 'B1', @j91),        -- hors de la fenetre de 90 jours : ecartee
        (7830605, NULL, 'D7830605', 'EN RECLAMATION', 'N', 'B1', @j30),           -- le declarant doit repondre : ecartee
        (7830606, NULL, 'D7830606', 'COMMANDE WEB', 'A', 'CMD_WEB', @j30),        -- les commandes web ont leur file : ecartee
        (7830607, NULL, 'D7830607', 'DEUX JOURS', 'W', 'B1', @j2);                -- a traiter, dans le delai
    """, ("@a", AgentV2), ("@c", CollegueV2), ("@h9", h9), ("@h10", jour.AddHours(10)), ("@hier", jour.AddDays(-1).AddHours(18)),
    ("@j8", jour.AddDays(-8).AddHours(11)), ("@j7", jour.AddDays(-7).AddHours(11)), ("@j30", jour.AddDays(-30)), ("@j91", jour.AddDays(-91)), ("@j2", jour.AddDays(-2))));

// ---- Les alertes adressees aux agents (TRA-018), dans la table de la V3 (tra.AlerteAgent, TRA-018_alertes-agents.sql : lot 40) ; leurs
// identifiants poses tels quels (le journal les nomme). Et deux actualites : une terminee hier, une qui finit aujourd'hui.
await Sql("""
    SET IDENTITY_INSERT commun.NEWS_RIG ON;
    INSERT INTO commun.NEWS_RIG (NEWSR_ID_NEWS_RIG, NEWSR_ORIGINE_NEWS, NEWSR_DATE_CREATION, NEWSR_NOM_AUTEUR_CREATION, NEWSR_DATE_DEBUT, NEWSR_DATE_FIN,
        NEWSR_ACTIF, NEWSR_OBSOLETE, NEWSR_DESCRIPTION) VALUES
        (7830801, 'AMITEL', @j7, 'amitel', @j7, @hier, 1, 0, 'Terminee hier.'),
        (7830802, 'AMITEL', @j7, 'amitel', @j7, @jour, 1, 0, '{\rtf1\ansi{\fonttbl{\f0 Arial;}}\f0 Nouvelle version \''e9crite\par Red\''e9marrez RIG.}');
    SET IDENTITY_INSERT commun.NEWS_RIG OFF;
    SET IDENTITY_INSERT tra.AlerteAgent ON;
    INSERT INTO tra.AlerteAgent (Id, IdCompte, Libelle, Categorie, CreeeLe, LueLe, AcquitteeLe, IdActualite)
    SELECT v.Id, c.Id, v.Libelle, v.Categorie, v.CreeeLe, v.LueLe, v.AcquitteeLe, v.IdActualite
    FROM (VALUES
        (7830701, @a, N'Dossier 2026B07830 a verifier' + NCHAR(13) + NCHAR(10) + N'Le Kbis est reparti en erreur.', N'Erreur', @moins2h, NULL, NULL, NULL), -- recue
        (7830702, @a, N'Reunion de service', N'Warning', @hier, @hier, NULL, NULL),                     -- recue, deja lue
        (7830703, @a, N'Deja traitee', N'Information', @moins3h, NULL, @moins1h, NULL),                -- acquittee : ecartee
        (7830704, @a, N'Pour plus tard', N'Information', @plus1h, NULL, NULL, NULL),                    -- creee dans une heure : ecartee
        (7830705, @a, N'Livraison terminee', N'Information', @moins5h, NULL, NULL, 7830801),           -- son actualite est terminee : ecartee
        (7830706, @a, N'Livraison 2026.1', N'Information', @moins5h, NULL, NULL, 7830802),             -- son actualite finit aujourd'hui : recue
        (7830707, @c, N'Pour le collegue', N'Erreur', @moins2h, NULL, NULL, NULL))                     -- a un autre agent : ecartee
        AS v (Id, IdV2, Libelle, Categorie, CreeeLe, LueLe, AcquitteeLe, IdActualite)
    JOIN soc.Compte AS c ON c.IdV2 = v.IdV2;
    SET IDENTITY_INSERT tra.AlerteAgent OFF;
    """, ("@a", AgentV2), ("@c", CollegueV2), ("@j7", jour.AddDays(-7)), ("@hier", jour.AddDays(-1)), ("@jour", jour),
    ("@moins1h", maintenant.AddHours(-1)), ("@moins2h", maintenant.AddHours(-2)), ("@moins3h", maintenant.AddHours(-3)),
    ("@moins5h", maintenant.AddHours(-5)), ("@plus1h", maintenant.AddHours(1)));

// ---- Les fonctions du menu (TRA-019) : l'agent a PROC_DCA, pas PROC_DCA_RELANCE ; OUVERTURE_DOSSIER n'est pas une fonction de RIG v2.
await Sql("""
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('PROC_DCA', 'Comptes annuels', 'DLL'), ('PROC_DCA_RELANCE', 'Relances DCA', 'DLL');
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_DCA', 'Comptes annuels du banc');
    INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_DCA', 'PROC_DCA');
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_DCA' FROM soc.Compte WHERE CompteWindows = @a;
    """, ("@a", Agent));

// ============================================================ LE SERVEUR EN MEMOIRE

await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
{
    s.WebHost.UseTestServer();
    s.Logging.SetMinimumLevel(LogLevel.Error);
    s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
    s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
    // Le calcul de fond n'attend pas une minute entre deux passages dans le banc : il est joue a la main (section 4).
    s.Configuration[CalculAlertesGreffes.Reglage] = "3600";
});
await app.StartAsync();
HttpClient Client(string? compte)
{
    var c = app.GetTestClient();
    if (compte is not null) c.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
    return c;
}
var http = Client(Agent);
ClientServeur Pont(string compte)
{
    Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, compte);
    try { return new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
    finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
}
var pont = Pont(Agent);

// ============================================================ 1. TRA-003 : LES CHIFFRES CLES DU GREFFE

var chiffres = (await http.GetFromJsonAsync<ChiffresAccueil>(RoutesAccueil.Pour(RoutesAccueil.Chiffres, Greffe), json))!;
ChiffreFamille F(ChiffresAccueil c, string code) => c.Familles.Single(f => f.Code == code);
Exiger(chiffres.Familles.Select(f => f.Code).SequenceEqual([FamillesChiffres.Formalites, FamillesChiffres.Dca, FamillesChiffres.Inscriptions, FamillesChiffres.Radiations, FamillesChiffres.Requisitions])
       && F(chiffres, FamillesChiffres.Formalites) is { Agent: 1, Greffe: 2, Libelle: "Formalités validées" }
       && F(chiffres, FamillesChiffres.Dca) is { Agent: 1, Greffe: 1 }
       && F(chiffres, FamillesChiffres.Inscriptions) is { Agent: 3, Greffe: 3 }
       && F(chiffres, FamillesChiffres.Radiations) is { Agent: 0, Greffe: 1 }
       && F(chiffres, FamillesChiffres.Requisitions) is { Agent: 1, Greffe: 1 },
    "TRA-003 CA01 : les cinq jauges de RIG v2 comptent les demandes validees depuis minuit, pour l'agent et pour le greffe ; hier, un autre traitement, "
    + "une autre categorie de depot, « INS » face a « ins_% », « ARAD » et « REQUIS » sont ecartes ; une demande sortie deux fois compte deux fois, comme RIG v2 "
    + $"({string.Join(", ", chiffres.Familles.Select(f => $"{f.Code} {f.Agent}/{f.Greffe}"))})");
Exiger(F(chiffres, FamillesChiffres.Formalites) is { Reclamations: { Agent: 1, Greffe: 1 }, Refus: { Agent: 0, Greffe: 1 } }
       && F(chiffres, FamillesChiffres.Dca) is { Reclamations: { Agent: 1, Greffe: 1 }, Refus: { Agent: 0, Greffe: 1 } }
       && chiffres.Familles.Where(f => f.Code is not (FamillesChiffres.Formalites or FamillesChiffres.Dca)).All(f => f.Reclamations is null && f.Refus is null),
    "TRA-003 CA02 : « Réclamations / Refus » du jour sous les formalites (passage CFE seulement : la reclamation sans passage est ecartee) et sous les DCA, "
    + "pas sous les autres jauges");
Exiger(F(chiffres, FamillesChiffres.Formalites) is { EchelleAgent: 30, EchelleGreffe: 70, Tranches: 5 }
       && F(chiffres, FamillesChiffres.Dca) is { EchelleAgent: 140, EchelleGreffe: 60, Tranches: 4 }
       && F(chiffres, FamillesChiffres.Inscriptions) is { EchelleAgent: 180, EchelleGreffe: 40 }
       && F(chiffres, FamillesChiffres.Radiations) is { EchelleAgent: 100, EchelleGreffe: 10, Tranches: 4 }
       && F(chiffres, FamillesChiffres.Requisitions) is { EchelleAgent: 100, EchelleGreffe: 48 } && !chiffres.TousLesAgents,
    "TRA-003 CA03 : le haut d'une jauge est le reglage du greffe (MAXVALUE_ONLYUSER_GRAPH_RCS = 30), un reglage qui n'est pas un entier est ignore, "
    + "sinon les defauts de RIG v2 ; un agent du service RCS voit ses propres chiffres");
Exiger(chiffres is { Traites: { Agent: 10, Greffe: 12 }, ATraiter: 4, HorsDelai: 2 }
       && chiffres.PlusAnciennes.Select(d => d.Numero).SequenceEqual(["D7830603", "D7830601"])
       && chiffres.PlusAnciennes[0] is { Jours: 30, Dossier: "2026B07830", Nom: "TRENTE JOURS" } && chiffres.PlusAnciennes[1].Jours == 8,
    "TRA-003 CA04 : « Dossiers traités » compte chaque demande validee une fois ; « Hors délai légal » : les demandes a traiter (A, Q, I, W, 90 jours, hors "
    + $"commandes web) creees il y a plus de 7 jours, la plus ancienne en tete ; a 7 jours, pas encore (traites {chiffres.Traites}, a traiter {chiffres.ATraiter}, "
    + $"hors delai {chiffres.HorsDelai})");
var duChef = (await Client(Chef).GetFromJsonAsync<ChiffresAccueil>(RoutesAccueil.Pour(RoutesAccueil.Chiffres, Greffe), json))!;
Exiger(duChef.TousLesAgents && F(duChef, FamillesChiffres.Formalites).Agent == 0 && F(duChef, FamillesChiffres.Formalites).Greffe == 2,
    "TRA-003 CA03 : le service CDG voit les chiffres de tout le greffe (RigConsoleAccueilConnexion.UserTableauDeBordCompteurView)");
var anonyme = await Client(null).GetAsync(RoutesAccueil.Pour(RoutesAccueil.Chiffres, Greffe));
var absent = await http.GetAsync(RoutesAccueil.Pour(RoutesAccueil.Chiffres, GreffeAbsent));
var muet = await http.GetAsync(RoutesAccueil.Pour(RoutesAccueil.Chiffres, GreffeMuet));
var etranger = await Client(Etranger).GetAsync(RoutesAccueil.Pour(RoutesAccueil.Chiffres, Greffe));
Exiger(anonyme.StatusCode == HttpStatusCode.Unauthorized && absent.StatusCode == HttpStatusCode.NotFound && muet.StatusCode == HttpStatusCode.ServiceUnavailable
       && etranger.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
    $"TRA-003 CA05 : la route des chiffres : sans session 401, greffe absent 404, base muette 503, compte hors du greffe {(int)etranger.StatusCode}, sans repli");

// Le pont : les mesures de l'accueil viennent de la base ; sans serveur, la demonstration, marquee « exemple » ; en panne, jamais elle.
var donnees = new DonneesAccueil
{
    SourceChiffres = () => DonneesAccueil.LireChiffresAsync(pont, Greffe),
    SourceAlertes = () => DonneesAccueil.LireAlertesAsync(pont, Greffe),
    SourceDroits = codes => DonneesAccueil.LireDroitsAsync(pont, Greffe, codes),
    SourceMarque = (id, lue) => DonneesAccueil.MarquerAsync(pont, Greffe, id, lue),
    SourceAcquittement = id => DonneesAccueil.AcquitterAsync(pont, Greffe, id),
};
await donnees.Relever(["PROC_DCA", "PROC_DCA_RELANCE", "OUVERTURE_DOSSIER"]);
var demo = new MesuresPerf().Relever();
var mesures = donnees.Mesures(() => demo);
MesurePerf M(MesurePerf[] ms, string libelle) => ms.Single(m => m.Libelle == libelle);
Exiger(donnees.NoteChiffres().Note is null && mesures.Length == 7 && !mesures.Any(m => demo.Contains(m))
       && M(mesures, MesuresPerf.LibelleTraites) is { Valeur: "10", Part: 83, ObjectifTexte: "greffe : 12 aujourd'hui" }
       && M(mesures, MesuresPerf.LibelleHorsDelai) is { Valeur: "2", Statut: "alerte", Part: 50 }
       && M(mesures, "Formalités validées") is { Valeur: "1", Part: 3, Statut: "alerte", ObjectifTexte: "sur 30 · réclamations 1 · refus 0" }
       && M(mesures, "Inscriptions / Modifications / Renouvellements") is { Valeur: "3", ObjectifTexte: "sur 180" }
       && donnees.NombreHorsDelai == 2 && donnees.HorsDelai().Select(h => h.Numero).SequenceEqual(["D7830603", "D7830601"]),
    "TRA-003 CA05 : l'accueil branche montre les chiffres de la base (aucune mesure de la demonstration, aucune note) : traites, hors delai et les cinq jauges, "
    + $"leur couleur suivant les tranches de RIG v2 ({string.Join(" | ", mesures.Select(m => $"{m.Libelle} {m.Valeur} {m.Statut}"))})");
var sansServeur = new DonneesAccueil
{
    SourceChiffres = () => DonneesAccueil.LireChiffresAsync(null, null), SourceAlertes = () => DonneesAccueil.LireAlertesAsync(null, null),
    SourceDroits = codes => DonneesAccueil.LireDroitsAsync(null, null, codes),
};
await sansServeur.Relever(["PROC_DCA_RELANCE"]);
Exiger(sansServeur.Demo && sansServeur.NoteChiffres().Note == "exemple" && sansServeur.Mesures(() => demo).SequenceEqual(demo)
       && sansServeur.AlertesVue(maintenant) is null && sansServeur.Interdites.Length == 0 && sansServeur.PeutOuvrir("PROC_DCA_RELANCE"),
    "TRA-003 CA05 : sans serveur, la demonstration est marquee « exemple » ; aucune alerte d'agent, aucun ecran interdit");
var enPanne = new DonneesAccueil
{
    SourceChiffres = () => DonneesAccueil.LireChiffresAsync(pont, GreffeAbsent), SourceAlertes = () => DonneesAccueil.LireAlertesAsync(pont, GreffeAbsent),
    SourceDroits = codes => DonneesAccueil.LireDroitsAsync(pont, GreffeAbsent, codes),
};
await enPanne.Relever(["PROC_DCA"]);
Exiger(!enPanne.Demo && enPanne.Mesures(() => demo).Length == 0 && enPanne.NoteChiffres() is { Note: "Chiffres du greffe non lus", Detail.Length: > 0 }
       && enPanne.AlertesVue(maintenant) is { Lignes.Length: 0, Note.Length: > 0 },
    "TRA-003 CA05 : en panne, aucun chiffre (jamais la demonstration) : la note dit que les chiffres ne sont pas lus, et pourquoi");

// La session de l'accueil (l'ecran) : ses mesures, ses chiffres et sa note, dans un bac a sable (jamais l'etat reel de l'utilisateur).
var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
Environment.SetEnvironmentVariable("RIGV3_ETAT", Path.Combine(Path.GetTempPath(), "rigv3-accueil-banc-" + Guid.NewGuid().ToString("N") + ".json"));
try
{
    var session = new SessionAccueil(AccueilEtat.Charger())
    {
        Donnees = donnees, SourceComptes = () => Task.FromResult(new LectureEcranMain<AlertesLues>("serveur", null, Greffe, new AlertesLues([]))),
        SourceConflits = () => Task.FromResult<AlerteFichesEnConflit?>(null),
    };
    session.Initialiser();
    await donnees.Releve;
    session.RelevePerf();
    VuePlanAccueil Vue() => session.Vue(new ContexteAccueil(false, null)).Accueil;
    DemandeAccueil? Agir(string geste, object? valeur = null) => session.Agir(geste, JsonSerializer.SerializeToElement(valeur));
    var vue = Vue();
    Exiger(vue.Chiffres is { Valeur2: "10", Valeur3: "2", Alerte3: true, Note: null } && vue.Nouveau is { MesuresExemple: false }
           && vue.Tuiles.Where(t => t.Id == "performance").All(t => !t.Exemple && t.Performance!.Any(m => m.Valeur == "10"))
           && vue.Tuiles.Where(t => t.Id is "taches" or "activite").All(t => t.Exemple),
        "TRA-003 CA05 : l'accueil (ancien et nouveau) montre « Dossiers traités » 10 et « Hors délai légal » 2 de la base, sans la mention « exemple » ; "
        + "les tuiles encore calculees sur la demonstration (taches, activite) la portent");
    Agir("chiffre", 3);
    Exiger(Vue().Proue is { Rang: 3, Compte: "2" } p3 && p3.HorsDelai.Select(h => h.Numero).SequenceEqual(["D7830603", "D7830601"]) && p3.HorsDelai[0].Creation == jour.AddDays(-30).ToString("dd/MM/yyyy"),
        "TRA-003 CA04 : le chiffre « Hors délai légal » deplie les demandes de la base, la plus ancienne en tete, avec sa date de creation");
    Agir("chiffre", 3);

    // ============================================================ 2. TRA-018 : LES ALERTES DE L'AGENT

    var lues = (await http.GetFromJsonAsync<AlertesAgent>(RoutesAccueil.Pour(RoutesAccueil.Alertes, Greffe), json))!;
    Exiger(lues.Alertes.Select(a => a.Id).SequenceEqual([7830701, 7830706, 7830702]),
        "TRA-018 CA01 : l'agent recoit SES alertes non acquittees, creees au plus tard maintenant, sauf celle d'une actualite terminee, la plus recente d'abord ; "
        + $"ni l'acquittee, ni celle de dans une heure, ni celle du collegue ({string.Join(", ", lues.Alertes.Select(a => a.Id))})");
    Exiger(lues.Alertes[0] is { Libelle: "Dossier 2026B07830 a verifier", Texte: "Le Kbis est reparti en erreur.", Categorie: CategoriesAlerteAgent.Erreur, LueLe: null }
           && lues.Alertes[1] is { Texte: "Nouvelle version écrite\nRedémarrez RIG.", LueLe: null }
           && lues.Alertes[2] is { Categorie: CategoriesAlerteAgent.Avertissement, LueLe: not null } && lues.NonLues == 2,
        $"TRA-018 CA02 : le texte d'une alerte est la suite de son libelle, ou la description (RTF lu en clair) de son actualite ; deux non lues ({lues.Alertes[1].Texte})");
    var vueAlertes = donnees.AlertesVue(maintenant)!;
    Exiger(vueAlertes is { NonLues: 2, Niveau: "erreur", Note: null } && vueAlertes.Lignes[0] is { Lue: false, Niveau: "erreur" } && vueAlertes.Lignes[2] is { Lue: true, Niveau: "avertissement" }
           && vueAlertes.Lignes[2].Quand.StartsWith(jour.AddDays(-1).ToString("dd/MM/yyyy"), StringComparison.Ordinal) && !vueAlertes.Lignes[0].Quand.Contains('/'),
        "TRA-018 CA05 : la marque de l'accueil compte les non lues et prend la couleur de la plus grave (erreur) ; une alerte d'aujourd'hui dit son heure, une plus ancienne sa date");

    var journalAvant = await Journal();
    Agir("alerteAgent", 7830706);
    await session.GesteAlertes;
    var ouverte = Vue().Chiffres.Alertes!.Lignes.Single(l => l.Id == 7830706);
    Exiger(ouverte is { Ouverte: true, Lue: true } && await Valeur("SELECT LueLe FROM tra.AlerteAgent WHERE Id = 7830706") is DateTime
           && await Journal() == journalAvant + 1,
        "TRA-018 CA02 : ouvrir une alerte la deplie et la marque lue dans la base (tra.AlerteAgent.LueLe), au journal des gestes");
    Agir("alerteAgentLue", 7830706);
    await session.GesteAlertes;
    Exiger(Vue().Chiffres.Alertes!.Lignes.Single(l => l.Id == 7830706).Lue == false && await Valeur("SELECT LueLe FROM tra.AlerteAgent WHERE Id = 7830706") is null
           && await Journal() == journalAvant + 2,
        "TRA-018 CA02 : « Marquer comme non lue » vide sa date de lecture (jumeau : elle redevient non lue)");
    var deja = await http.PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Lue, Greffe, 7830702), new MarqueAlerte(true), json);
    Exiger(deja.StatusCode == HttpStatusCode.OK && await Journal() == journalAvant + 2, "TRA-018 CA02 : marquer lue une alerte deja lue n'ecrit rien");

    Agir("alerteAgentTraitee", 7830701);
    await session.GesteAlertes;
    var acquitteeLe = await Valeur("SELECT AcquitteeLe FROM tra.AlerteAgent WHERE Id = 7830701");
    var relues = (await http.GetFromJsonAsync<AlertesAgent>(RoutesAccueil.Pour(RoutesAccueil.Alertes, Greffe), json))!;
    Exiger(acquitteeLe is DateTime && !Vue().Chiffres.Alertes!.Lignes.Any(l => l.Id == 7830701) && relues.Alertes.Select(a => a.Id).SequenceEqual([7830706, 7830702])
           && await Journal() == journalAvant + 3,
        "TRA-018 CA03 : « Marquer comme traitée » acquitte l'alerte dans la base : elle quitte la liste et n'y revient pas a la relecture ; au journal des gestes");
    var encore = await (await http.PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Acquitter, Greffe, 7830701), new { }, json)).Content.ReadFromJsonAsync<AlerteAgent>(json);
    Exiger(encore is { AcquitteeLe: not null } && Equals(await Valeur("SELECT AcquitteeLe FROM tra.AlerteAgent WHERE Id = 7830701"), acquitteeLe)
           && await Journal() == journalAvant + 3,
        "TRA-018 CA03 : l'acquitter une seconde fois ne reecrit rien : le premier acquittement garde sa date");
    var duCollegue = await http.PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Acquitter, Greffe, 7830707), new { }, json);
    var inconnue = await http.PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Lue, Greffe, 7839999), new MarqueAlerte(true), json);
    var parLeCollegue = await Client(Collegue).PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Lue, Greffe, 7830707), new MarqueAlerte(true), json);
    Exiger(duCollegue.StatusCode == HttpStatusCode.NotFound && inconnue.StatusCode == HttpStatusCode.NotFound
           && await Valeur("SELECT AcquitteeLe FROM tra.AlerteAgent WHERE Id = 7830707") is null
           && parLeCollegue.StatusCode == HttpStatusCode.OK && await Journal() == journalAvant + 4,
        "TRA-018 CA04 : l'alerte d'un autre agent n'est ni acquittee ni marquee (404, rien d'ecrit) ; son destinataire, lui, la marque (jumeau accepte)");
    var ligne = await Valeur("SELECT CONCAT(Ecran, '|', Verbe, '|', Objet, '|', IdObjet) FROM soc.Journal WHERE Famille = 'alerte-agent' AND Verbe = 'a valide'");
    Exiger(ligne is "Accueil|a valide|l'alerte « Dossier 2026B07830 a verifier »|7830701",
        $"TRA-018 CA04 : le journal nomme l'ecran, le geste, l'alerte et son identifiant ({ligne})");
    Exiger((await Client(null).GetAsync(RoutesAccueil.Pour(RoutesAccueil.Alertes, Greffe))).StatusCode == HttpStatusCode.Unauthorized
           && (await http.GetAsync(RoutesAccueil.Pour(RoutesAccueil.Alertes, GreffeAbsent))).StatusCode == HttpStatusCode.NotFound,
        "TRA-018 CA04 : les alertes de l'agent : sans session 401, greffe absent 404");
    // Une alerte deposee par un autre geste de la V3 (AlertesDesAgents.DeposerAsync) est recue a la releve suivante.
    await using (var cn = new SqlConnection(greffe.Connexion))
    {
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var idAgent = (int)(await Valeur("SELECT Id FROM soc.Compte WHERE IdV2 = @a", ("@a", AgentV2)))!;
        await AlertesDesAgents.DeposerAsync(cn, tx, idAgent, "Votre export est pret", CategoriesAlerteAgent.Information, DateTime.Now.AddSeconds(-1), null, CancellationToken.None);
        await tx.CommitAsync();
    }
    await donnees.Relever(["PROC_DCA", "PROC_DCA_RELANCE", "OUVERTURE_DOSSIER"]);
    Exiger(donnees.AlertesVue(DateTime.Now) is { Lignes: [{ Libelle: "Votre export est pret", Lue: false }, ..] } a5 && a5.NonLues == 2,
        "TRA-018 CA01 : une alerte deposee pour l'agent arrive a la releve suivante, en tete et non lue");

    // ============================================================ 3. TRA-019 : LE MENU

    var droits = await (await http.PostAsJsonAsync(RoutesAccueil.Pour(RoutesAccueil.Menu, Greffe), new FonctionsDuMenu(["PROC_DCA", "PROC_DCA_RELANCE", "OUVERTURE_DOSSIER", " "]), json))
        .Content.ReadFromJsonAsync<DroitsDuMenu>(json);
    Exiger(droits is { Fonctions: [{ Code: "PROC_DCA", Connue: true, Autorisee: true }, { Code: "PROC_DCA_RELANCE", Connue: true, Autorisee: false },
                                    { Code: "OUVERTURE_DOSSIER", Connue: false, Autorisee: true }] },
        "TRA-019 CA02 : le serveur dit ce que l'agent ouvre : la fonction qu'il a (soc.Droit), pas celle qu'il n'a pas ; un ecran de la V3 qui n'est pas une fonction "
        + "de RIG v2 est ouvert a tous");
    Exiger(Vue().Menu is { Interdites: ["PROC_DCA_RELANCE"], Refus: null } && Agir("ouvrir", "PROC_DCA_RELANCE") is null
           && Vue().Menu.Refus == "Vous n'êtes pas autorisé à exécuter le processus 'PROC_DCA_RELANCE'.",
        "TRA-019 CA02 : l'ecran interdit reste au menu, grise ; l'ouvrir est refuse avec le message de RIG v2 (FORM_ACCUEIL._ExecuteProcessusFromMenu)");
    Exiger(Agir("ouvrir", "PROC_DCA") is { Quoi: DemandeAccueil.OuvrirCode, Valeur: "PROC_DCA" } && Vue().Menu.Refus is null
           && Agir("ouvrir", "OUVERTURE_DOSSIER") is { Quoi: DemandeAccueil.OuvrirCode },
        "TRA-019 CA02 : l'ecran permis s'ouvre dans son onglet (jumeau accepte) et efface le refus ; un ecran de la V3 aussi");
}
finally { Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant); }

// CA01 : chaque ecran du menu ouvre un ecran porte -- un ecran fait main (une branche de web/src/plan/Aiguillage.tsx) ou un ecran genere (son
// descripteur) --, jamais l'ecran « a venir » de PlanTravail.OuvrirCode.
var aiguillage = File.ReadAllText(Path.Combine(racine, "web", "src", "plan", "Aiguillage.tsx"));
var faitsMain = Regex.Matches(aiguillage, @"case '([A-Z_0-9]+)':").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
var sansEcran = MenuAccueil.Moments.SelectMany(m => m.Ecrans).Select(e => e.Code).Distinct()
    .Where(code => !faitsMain.Contains(code) && RigV3Desktop.Pont.EcransGeneres.CatalogueGenere.Descripteur(code) is null).ToList();
Exiger(sansEcran.Count == 0,
    $"TRA-019 CA01 : chacun des {MenuAccueil.Moments.SelectMany(m => m.Ecrans).Count()} ecrans du menu ouvre un ecran porte (fait main ou genere)"
    + (sansEcran.Count == 0 ? "" : $" ; sans ecran : {string.Join(", ", sansEcran)}"));
Exiger(Regex.IsMatch(File.ReadAllText(Path.Combine(racine, "web", "src", "accueil", "Menu.tsx")), @"interdite=\{interdite\((e|f)\.code\)\}")
       && File.ReadAllText(Path.Combine(racine, "web", "src", "accueil", "Menu.tsx")).Contains("{menu.refus && <p className=\"rig-menu__vide\" role=\"alert\">{menu.refus}</p>}"),
    "TRA-019 CA03 : le menu de l'accueil grise chaque ecran interdit et affiche le refus (Menu.tsx ; le rendu est prouve par Menu.test.tsx)");

// ============================================================ 4. EXP-013 : LE CALCUL DE FOND DES ALERTES DE CHAQUE GREFFE

// La base de l'autre greffe a de quoi compter l'alerte 36 (DCA demat en attente) et l'alerte 38 (demandes interrompues d'un traitement de
// l'onglet RCS du menu) ; les tables des autres alertes lui manquent : elles echouent. Depuis REF-001 (origin 114904f0, dans main au lot 29),
// la 38 lit le menu de RIG v2 dans ref.Menu* (LectureAlertes.cs), que toute base V3 a par migration : le menu du jeu y passe par le vrai
// import (lot 30 du plan-78e3a1ea, tests/Communs/ImportReferentiels.cs). Une seule demande compte : interrompue (I) d'un traitement de
// l'onglet RCS ; ni celle d'un autre onglet, ni celle d'un traitement RCS en attente (Q).
await Executer(autre.Connexion, """
    INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'RCS', N'Registre');
    INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT @av2, @a, 'ACCUEIL', 'Agent', 'BACCUEIL', 'M.', @g, Id, 0 FROM soc.Service;
    INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc de l''accueil');
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL);
    INSERT INTO v2.DEMANDE VALUES (1, 'Q', 'DCADEMAT'), (2, 'Q', 'DCADEMAT'), (3, 'A', 'DCADEMAT'),
        (5, 'I', 'BANC_RCS'), (6, 'I', 'BANC_JUD'), (7, 'Q', 'BANC_RCS');
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('BANC_RCS', 'Traitement RCS du banc', 'DLL'), ('BANC_JUD', 'Traitement judiciaire du banc', 'DLL');
    CREATE TABLE v2.MENU_ONGLET (MONGL_NOM varchar(40) NOT NULL PRIMARY KEY, MONGL_LIBELLE varchar(80) NULL);
    INSERT INTO v2.MENU_ONGLET VALUES ('RCS', 'RCS'), ('JUDICIAIRE', 'Judiciaire');
    CREATE TABLE v2.MENU_SOUSMENU (MSSMNU_NOM varchar(40) NOT NULL PRIMARY KEY, MSSMNU_LIBELLE varchar(80) NULL);
    INSERT INTO v2.MENU_SOUSMENU VALUES ('BANC_SM_RCS', 'Traitements RCS'), ('BANC_SM_JUD', 'Traitements judiciaires');
    CREATE TABLE v2.MENU_ONGLET_SOUSMENU (MOSM_ID_MOSM int NOT NULL PRIMARY KEY, MOSM_MONGL_NOM varchar(40) NULL, MOSM_MSSMNU_NOM varchar(40) NULL);
    INSERT INTO v2.MENU_ONGLET_SOUSMENU VALUES (1, 'RCS', 'BANC_SM_RCS'), (2, 'JUDICIAIRE', 'BANC_SM_JUD');
    CREATE TABLE v2.MENU_SOUSMENU_PROCESSUS (MSMP_ID_MSMP int NOT NULL PRIMARY KEY, MSMP_MSSMNU_NOM varchar(40) NULL, MSMP_PROCF_CODE_PROC varchar(40) NULL);
    INSERT INTO v2.MENU_SOUSMENU_PROCESSUS VALUES (1, 'BANC_SM_RCS', 'BANC_RCS'), (2, 'BANC_SM_JUD', 'BANC_JUD');
    """, ("@g", GreffeAutre), ("@a", Agent), ("@av2", AgentV2));
await ImportReferentiels.ImporterAsync(autre.Connexion, "MENU_ONGLET", "MENU_SOUSMENU", "MENU_ONGLET_SOUSMENU", "MENU_SOUSMENU_PROCESSUS");
// La V3 ne lit plus ces copies : retirees, une 38 revenue a v2.MENU_* echouerait et perdrait son compte.
await Executer(autre.Connexion, "DROP TABLE v2.MENU_SOUSMENU_PROCESSUS, v2.MENU_ONGLET_SOUSMENU, v2.MENU_SOUSMENU, v2.MENU_ONGLET;");
var calcul = app.Services.GetRequiredService<CalculAlertesGreffes>();
var partages = app.Services.GetRequiredService<ComptesPartages>();
var passage = await calcul.PasserAsync();
var parGreffe = passage.ToDictionary(p => p.Greffe);
Exiger(parGreffe.Keys.Order().SequenceEqual([Greffe, GreffeAutre, GreffeMuet]) && parGreffe[GreffeMuet].Erreur is { Length: > 0 }
       && parGreffe[GreffeAutre] is { Erreur: null, Comptees: > 0 } && partages.Gardes(GreffeAutre) is { CalculesLe: not null }
       && partages.Gardes(GreffeMuet) is null && partages.Gardes(GreffeSansBase) is null,
    "EXP-013 CA01 : un passage du serveur compte les alertes de chaque greffe du catalogue dont la base V3 existe et les garde ; la base muette est notee et "
    + $"n'arrete pas les autres ; le greffe sans base V3 n'est pas compte ({string.Join(", ", passage.Select(p => $"{p.Greffe} {p.Comptees}/{p.SansCompte}{(p.Erreur is null ? "" : " panne")}"))})");
var servis = (await http.GetFromJsonAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, GreffeAutre), json))!;
// Elles ne lisent que le registre (rcs.*, lots 18, 26 et 27) : ses tables existent dans toute base V3, vides ici, donc zero et non « sans compte ».
int[] registre = [55, 165, 185, 190, 212, 213, 223, 279];
Exiger(servis.Comptes.Single(c => c.Code == 36).Nombre == 2 && servis.Comptes.Single(c => c.Code == 38).Nombre == 1
       && registre.All(code => servis.Comptes.Single(c => c.Code == code).Nombre == 0)
       && servis.Comptes.Where(c => c.Code is not (36 or 38) && !registre.Contains(c.Code)).All(c => c.Nombre is null) && servis.CalculesLe is not null,
    "EXP-013 CA04 : une alerte dont la requete echoue est servie sans compte ; celles qui peuvent compter gardent le leur (celles du registre : 0 ; 36 : 2 DCA demat qualifiees ; "
    + "38 : 1 demande interrompue d'un traitement de l'onglet RCS, menu lu dans ref apres import) ; la date du calcul suit (comptees : "
    + string.Join(", ", servis.Comptes.Where(c => c.Nombre is not null).Select(c => $"{c.Code} = {c.Nombre}")) + ")");
int[] reservees = [.. LectureAlertes.Requetes.Where(r => r.Greffes.Length > 0).Select(r => r.Code)];
Exiger(reservees.Length > 0 && !servis.Comptes.Any(c => reservees.Contains(c.Code)) && servis.Comptes.Length == LectureAlertes.Requetes.Length - reservees.Length,
    $"EXP-013 CA03 : une alerte reservee a d'autres greffes (DESCALRT_GREFFE : {string.Join(", ", reservees)}) n'est ni calculee ni servie ici");
// Les comptes servis sont ceux du calcul de fond : une demande ajoutee depuis ne change rien avant le passage suivant -- la route ne compte pas.
await Executer(autre.Connexion, "INSERT INTO v2.DEMANDE VALUES (4, 'Q', 'DCADEMAT');");
var sansRecompter = (await http.GetFromJsonAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, GreffeAutre), json))!;
Exiger(sansRecompter.Comptes.Single(c => c.Code == 36).Nombre == 2 && sansRecompter.CalculesLe == servis.CalculesLe,
    "EXP-013 CA02 : la route sert les comptes que le serveur a calcules, sans recompter a la demande d'un ecran (une demande ajoutee depuis attend le passage suivant)");
await calcul.PasserAsync();
var apresPassage = (await http.GetFromJsonAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, GreffeAutre), json))!;
Exiger(apresPassage.Comptes.Single(c => c.Code == 36).Nombre == 3 && apresPassage.CalculesLe > servis.CalculesLe,
    "EXP-013 CA02 : le passage suivant compte la demande ajoutee, et la route sert ses comptes (jumeau)");
// Des comptes poses ne valent que le temps donne : passe ce temps, la route recompte a la demande (un passage manque ne fige pas l'accueil).
await partages.Poser(GreffeAutre, new AlertesLues([new CompteAlerte(36, 99)]) { CalculesLe = DateTime.UtcNow }, TimeSpan.FromMilliseconds(1), CancellationToken.None);
await Task.Delay(20);
var recomptes = (await http.GetFromJsonAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, GreffeAutre), json))!;
Exiger(recomptes.Comptes.Single(c => c.Code == 36).Nombre == 3,
    "EXP-013 CA05 : des comptes perimes ne sont plus servis : la route recompte dans la base (3, pas les 99 poses)");
var lus = await ComptesAlertes.LireAsync(pont, GreffeAutre);
Exiger(lus is { Mode: "serveur" } && lus.Valeur!.Comptes.Single(c => c.Code == 36).Nombre == 3 && lus.Valeur.CalculesLe is not null,
    "EXP-013 CA02 : le pont de l'accueil (ComptesAlertes) recoit les comptes du serveur et leur date");

await app.StopAsync();
Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "TransverseAccueilCheck : VERT" : $"TransverseAccueilCheck : ROUGE ({echecs.Count} echec(s))");
foreach (var e in echecs) Console.WriteLine("  - " + e);
return echecs.Count == 0 ? 0 : 1;
