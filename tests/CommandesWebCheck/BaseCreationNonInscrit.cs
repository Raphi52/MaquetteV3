using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;

// ============================================================ 11. CRÉER LE NON-INSCRIT D'UNE COMMANDE (lot 2 du plan « Commandes web : encart « Que
// faire ? » épuré et création du non-inscrit », plan-0bad6f9f, 18/12/2026). Sur des bases JETABLES et le vrai serveur en memoire : la route
// RoutesTraitementCommandesWeb.CreerNonInscrit (CreationNonInscritCommandesWeb.cs) cree le non-inscrit comme CreerNonInscritService de NéoRIG,
// le reprend s'il porte deja le SIREN, ou refuse avec le message de NéoRIG ; la lecture des commandes montre l'adresse de l'entreprise du flux.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants du jeu : 3 188 000 et plus. Jamais la base de dev partagee.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si la regle etait fausse :
//   - la date de travail WINS est au 30/12/2025, le jour du banc en 2026 : sans elle, le numero serait de 2026, pas « 2025NI00263 » ;
//   - la livraison de chaque commande (PARIS) differe de l'adresse de l'entreprise (GRENOBLE) : sans adresseRequisition, le non-inscrit
//     prendrait PARIS, et la commande qui n'a QUE la livraison serait creee au lieu d'etre refusee ;
//   - deux non-inscrits portent le SIREN repris : le plus ancien n'est pas le principal -- sans « le principal d'abord », il serait repris ;
//     leur entreprise porte aussi ce SIREN -- sans la reprise AVANT le refus, la commande serait refusee ;
//   - un SIREN sur un dossier RCS seul, un autre sur une entreprise seule : sans le controle, un doublon serait cree ;
//   - un SIREN de huit chiffres et une lettre ; une adresse sans code postal : sans les controles, une ligne serait ecrite ;
//   - une commande sans SIREN : sans « personne morale supposee », l'ecran ne dirait pas de verifier.
internal static class BancCreationNonInscrit
{
    private const string Greffe = "9318", Agent = "banc.cni";
    private const int IdV2Agent = 3188901;
    private const string SirenRepris = "552100554", SirenDossier = "418500003", SirenEntreprise = "418500002", SirenNeuf = "418500004";

    /// <summary>Le flux XML d'un etat d'endettement : la livraison a PARIS, et, si donnee, l'adresse de l'entreprise (adresseRequisition).</summary>
    private static byte[] Flux(string reference, string? siren, string denomination, (string? Voie, string? Cp, string? Ville)? entreprise)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>{reference}</referenceCommande></identifiantCommande>
              <coordonneesLivraison><adresseLigne1>ETUDE LIVRAISON</adresseLigne1><adresseLigne3>1 PLACE DE LA LIVRAISON</adresseLigne3>
                <codePostal>75001</codePostal><bureauDistributeur>PARIS</bureauDistributeur><codePays>FR</codePays></coordonneesLivraison>
              <document><identifiantDocument><typeDeProduit>ET-CP</typeDeProduit><identifiantPrivilegeNantissement>
                <siren>{siren}</siren><nomDenoRequisition>{denomination}</nomDenoRequisition>
                {(entreprise is { } a ? $"<adresseRequisition><adresse>{a.Voie}</adresse><codePostal>{a.Cp}</codePostal><bureauDistributeur>{a.Ville}</bureauDistributeur></adresseRequisition>" : "")}
                <typePrivilege>01</typePrivilege></identifiantPrivilegeNantissement></identifiantDocument><nbExemplaires>1</nbExemplaires></document>
            </documentParIdentifiantCommande>
            """);

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "creer le non-inscrit : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwCniCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwCniGreffe");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));

        async Task Executer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
        {
            await using var cn = new SqlConnection(connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        Task Sql(string sql, params (string Nom, object? Valeur)[] p) => Executer(greffe.Connexion, sql, p);
        async Task<string> Valeur(string sql)
        {
            await using var cn = new SqlConnection(greffe.Connexion);
            await cn.OpenAsync();
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }

        // L'agent (IdV2 = l'operateur de RIG v2), le greffe au catalogue.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'CNI', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_CNI', 'Banc CommandesWeb non-inscrit');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Cni', 'BCNI', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_CNI' FROM soc.Compte WHERE CompteWindows = @a;
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc des non-inscrits"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que la creation lit et ecrit, aux types de RIG v2 (Source\BaseDeDonnées\RigDatabase\dbo\Tables : NON_INSCRIT.sql,
        // ETABLISSEMENT.sql, DATE_TRAVAIL.sql), SANS leurs DEFAULT -- comme la base V3 de dev (CreationV2.DefautsRigDev).
        await Sql("""
            CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int IDENTITY(3188001, 1) NOT NULL PRIMARY KEY, AFFRE_DATE_CREATION datetime NULL);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int IDENTITY(3188101, 1) NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL,
                DMND_NOM varchar(255) NULL, DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_ID_AFFRE int NULL,
                DMND_DATE_CREATION datetime NULL, DMND_ID_DSRCS int NULL, DMND_ID_AUTRE int NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL,
                CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL, CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL,
                CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            CREATE TABLE v2.NON_INSCRIT (NINSC_ID_NINSC int IDENTITY(3188301, 1) NOT NULL PRIMARY KEY, NINSC_ID_RPRTR int NULL,
                NINSC_NUM_SIREN varchar(9) NULL, NINSC_CIVILITE varchar(7) NOT NULL, NINSC_PATRONYME varchar(70) NULL, NINSC_DENOMINATION varchar(max) NULL,
                NINSC_ETAT_INFO varchar(1) NOT NULL, NINSC_DATE_MAJ datetime NULL, NINSC_NUM_NON_INSCRIT varchar(11) NULL, NINSC_PRINCIPAL bit NOT NULL,
                NINSC_DATE_RADIATION datetime NULL, NINSC_TYPE_NON_INSCRIT varchar(5) NULL, NINSC_PM bit NOT NULL, NINSC_FORME_JURIDIQUE_UTI varchar(10) NULL,
                NINSC_INSCRIT_REGISTRE_METIER bit NOT NULL, NINSC_NI_SECONDAIRE bit NOT NULL, NINSC_ID_ADRBS int NULL);
            CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int IDENTITY(3188401, 1) NOT NULL PRIMARY KEY, ETBLS_ID_ADRBS int NULL, ETBLS_ID_NINSC int NULL,
                ETBLS_ID_DSRCS int NULL, ETBLS_NUM_ORDRE int NOT NULL, ETBLS_TYPE_ADRESSE varchar(10) NULL, ETBLS_ACTIVITE_IDEM bit NOT NULL,
                ETBLS_ETAT_INFO varchar(1) NOT NULL, ETBLS_COMMERCIAL bit NOT NULL, ETBLS_SUPPRIME bit NOT NULL, ETBLS_1ER_OUVERT_EN_FRANCE bit NOT NULL,
                ETBLS_AMBULANT bit NOT NULL, ETBLS_ATTENTE_PIECE bit NOT NULL);
            
            INSERT INTO ref.DateTravail (Code, DateTravail, DateFraicheur, EstAutomatique, EstActif) VALUES ('WINS', '20251230', NULL, 0, 1), ('WRCS', '20240102', NULL, 0, 1);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            -- RGNI (docs\reconstruction\numerotation-series.md, NUM-012 : ALC, 4, « NI », 5) : 262 numeros deja donnes en 2025.
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono) VALUES ('RGNI', 2025, 'ALC', 4, 'NI', 5, 1, 262);
            """);

        // Le non-inscrit a reprendre (deux lignes : l'ancienne n'est pas la principale), son entreprise ; un dossier RCS seul, une entreprise seule.
        await Sql($"""
            INSERT INTO ref.Pays (Code) SELECT 'FRA' WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = 'FRA');
            INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3188501, 'Morale'), (3188502, 'Morale'), (3188503, 'Morale');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
                (3188501, 3188501, '{SirenRepris}', 'PM', 'DEJA NON INSCRITE'), (3188502, 3188502, '{SirenEntreprise}', 'PM', 'ENTREPRISE SANS NI'),
                (3188503, 3188503, NULL, 'PM', 'DOSSIER SEUL');
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rec.DossierRcs ON;
            INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
                ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
                SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
                (3188503, 3188503, 'B1', '2019B18503', '{SirenDossier}', '20190312', 'C', 0, 0, '20190312', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
            SET IDENTITY_INSERT rec.DossierRcs OFF;
            SET IDENTITY_INSERT v2.NON_INSCRIT ON;
            INSERT INTO v2.NON_INSCRIT (NINSC_ID_NINSC, NINSC_ID_RPRTR, NINSC_NUM_SIREN, NINSC_CIVILITE, NINSC_DENOMINATION, NINSC_ETAT_INFO,
                NINSC_NUM_NON_INSCRIT, NINSC_PRINCIPAL, NINSC_PM, NINSC_INSCRIT_REGISTRE_METIER, NINSC_NI_SECONDAIRE) VALUES
                (3188201, 3188501, '{SirenRepris}', 'PM', 'DEJA NON INSCRITE (MIGRATION)', '1', '2019NI00001', 0, 1, 0, 0),
                (3188202, 3188501, '{SirenRepris}', 'PM', 'DEJA NON INSCRITE', '1', '2020NI00002', 1, 1, 0, 0);
            SET IDENTITY_INSERT v2.NON_INSCRIT OFF;
            """);
        var lilas = ("12 RUE DES LILAS", "38000", "GRENOBLE");
        async Task Commande(int id, string? siren, string denomination, (string?, string?, string?)? entreprise)
            => await Sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, 'IG', @r, @r, '20261201 08:34', 2, 'ET-CP', @s, @n, CONVERT(varbinary(max), @flux), 'A', '20261201')
                """, ("@id", id), ("@r", $"CNI-{id}"), ("@s", siren), ("@n", denomination), ("@flux", Flux($"CNI-{id}", siren, denomination, entreprise)));
        await Commande(3188601, SirenNeuf, "NOUVELLE ENTREPRISE BANC", lilas);
        await Commande(3188602, SirenRepris, "DEJA NON INSCRITE", lilas);
        await Commande(3188603, SirenDossier, "DOSSIER SEUL", lilas);
        await Commande(3188604, SirenEntreprise, "ENTREPRISE SANS NI", lilas);
        await Commande(3188605, "418500005", "LIVRAISON SEULE", null);
        await Commande(3188606, "41850000A", "SIREN FAUX", lilas);
        await Commande(3188607, null, "SANS SIREN BANC", ("3 AVENUE SANS SIREN", "38100", "GRENOBLE"));
        await Commande(3188608, "418500008", "SANS CODE POSTAL", ("4 RUE SANS CODE", null, "GRENOBLE"));

        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, Agent);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(HttpStatusCode Statut, ResultatGeste R)> Creer(int commande)
        {
            var geste = new GesteEcran(TypeGeste.Creer, [commande.ToString(System.Globalization.CultureInfo.InvariantCulture)], new Dictionary<string, string>());
            var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesTraitementCommandesWeb.CreerNonInscrit, Greffe), geste, json);
            var corps = await reponse.Content.ReadAsStringAsync();
            return (reponse.StatusCode, corps.Contains("\"fait\"", StringComparison.Ordinal)
                ? JsonSerializer.Deserialize<ResultatGeste>(corps, json)! : new ResultatGeste(false, $"HTTP {(int)reponse.StatusCode} « {corps} »"));
        }
        // Tout ce qu'une creation ecrirait : les fiches, le non-inscrit, l'etablissement, la demande et son affaire, le compteur RGNI.
        Task<string> Ecrit() => Valeur("""
            SELECT CONCAT((SELECT COUNT(*) FROM rcs.Adresse), '|', (SELECT COUNT(*) FROM rcs.Identite), '|', (SELECT COUNT(*) FROM v2.NON_INSCRIT), '|',
                          (SELECT COUNT(*) FROM v2.ETABLISSEMENT), '|', (SELECT COUNT(*) FROM v2.DEMANDE), '|', (SELECT COUNT(*) FROM v2.AFFAIRE), '|',
                          (SELECT ISNULL(MAX(Chrono), 0) FROM num.Compteur WHERE Type = 'RGNI'))
            """);
        static string Dit((HttpStatusCode Statut, ResultatGeste R) x) => $"{(int)x.Statut} « {x.R.Message} » [{string.Join(", ", x.R.Ids)}]";

        // --- 0. LA LECTURE montre l'adresse de l'ENTREPRISE du flux, jamais la livraison ; aucune pour la commande qui n'a que la livraison.
        var lues = await http.GetFromJsonAsync<CommandesWebLues>(RoutesEcransMain.Pour(RoutesCommandesWeb.Commandes, Greffe), json);
        var adresseLue = lues?.Lignes.FirstOrDefault(l => l.Id == 3188601)?.AdresseEntreprise;
        var sansAdresse = lues?.Lignes.FirstOrDefault(l => l.Id == 3188605);
        Exiger(adresseLue is { Voie: "12 RUE DES LILAS", CodePostal: "38000", Ville: "GRENOBLE", EnUneLigne: "12 RUE DES LILAS 38000 GRENOBLE" }
               && sansAdresse is { AdresseEntreprise: null },
            $"la lecture des commandes porte l'adresse de l'entreprise du flux, pas la livraison (lu : « {adresseLue?.EnUneLigne} » ; "
            + $"sans adresseRequisition : {(sansAdresse is null ? "commande absente" : sansAdresse.AdresseEntreprise?.EnUneLigne ?? "aucune")})");

        // --- 1. CRÉÉ : l'adresse de l'entreprise, l'entreprise, le non-inscrit et son etablissement, relus en base ; le numero RGNI de l'annee
        // de la date de travail WINS ; la demande CNI close validee.
        var avant = await Ecrit();
        var cree = await Creer(3188601);
        var lu = NonInscritCree.Lire(cree.R.Ids);
        var id = lu?.Id ?? 0;
        var ligneNi = await Valeur($"""
            SELECT CONCAT(n.NINSC_NUM_NON_INSCRIT, '|', n.NINSC_NUM_SIREN, '|', n.NINSC_CIVILITE, '|', CAST(n.NINSC_PM AS int), '|', n.NINSC_DENOMINATION, '|',
                          n.NINSC_ETAT_INFO, '|', CAST(n.NINSC_PRINCIPAL AS int), '|', CAST(n.NINSC_INSCRIT_REGISTRE_METIER AS int), '|',
                          CAST(n.NINSC_NI_SECONDAIRE AS int), '|', CASE WHEN n.NINSC_DATE_MAJ IS NULL THEN 'sans date' ELSE 'date' END, '|',
                          CASE WHEN n.NINSC_TYPE_NON_INSCRIT IS NULL THEN 'sans type' ELSE n.NINSC_TYPE_NON_INSCRIT END, ' # ',
                          e.SirenDeclare, '|', e.Civilite, '|', e.Denomination, ' # ',
                          a.NomVoie, '|', a.CodePostal, '|', a.Localite, '|', a.Pays, '|', ISNULL(a.NumeroVoie, '(null)'))
            FROM v2.NON_INSCRIT AS n JOIN rcs.Identite AS e ON e.Id = n.NINSC_ID_RPRTR LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
            WHERE n.NINSC_ID_NINSC = {id}
            """);
        var etablissement = await Valeur($"""
            SELECT STRING_AGG(CONCAT(t.ETBLS_TYPE_ADRESSE, '|', t.ETBLS_NUM_ORDRE, '|', CAST(t.ETBLS_ACTIVITE_IDEM AS int), '|', t.ETBLS_ETAT_INFO, '|',
                          CAST(t.ETBLS_COMMERCIAL AS int), '|', CAST(t.ETBLS_SUPPRIME AS int), '|', CAST(t.ETBLS_1ER_OUVERT_EN_FRANCE AS int), '|',
                          CAST(t.ETBLS_AMBULANT AS int), '|', CAST(t.ETBLS_ATTENTE_PIECE AS int), '|',
                          CASE WHEN t.ETBLS_ID_ADRBS = e.IdAdresse THEN 'adresse de l''entreprise' ELSE 'autre adresse' END), ' / ')
            FROM v2.ETABLISSEMENT AS t JOIN v2.NON_INSCRIT AS n ON n.NINSC_ID_NINSC = t.ETBLS_ID_NINSC JOIN rcs.Identite AS e ON e.Id = n.NINSC_ID_RPRTR
            WHERE t.ETBLS_ID_NINSC = {id}
            """);
        var demande = await Valeur("""
            SELECT STRING_AGG(CONCAT(DMND_CODE_PROSS, '|', DMND_ETAT_DEMANDE, '|', CAST(DMND_EN_COURS AS int), '|', DMND_NOM, '|', DMND_ID_UTLST), ' / ')
            FROM v2.DEMANDE
            """);
        var journal = await Valeur($"SELECT COUNT(*) FROM soc.Journal WHERE Verbe = 'a cree' AND Objet = 'le non-inscrit 2025NI00263' AND IdObjet = '{id}'");
        Exiger(cree.Statut == HttpStatusCode.OK && cree.R is { Fait: true, Message: "Non-inscrit créé." }
               && lu is { Numero: "2025NI00263", Repris: false, PersonneMoraleSupposee: false } && id > 0
               && ligneNi == $"2025NI00263|{SirenNeuf}|PM|1|NOUVELLE ENTREPRISE BANC|1|1|0|0|date|sans type # "
                             + $"{SirenNeuf}|PM|NOUVELLE ENTREPRISE BANC # 12 RUE DES LILAS|38000|GRENOBLE|FRA|(null)"
               && etablissement == "NQ|1|0|1|0|0|0|0|0|adresse de l'entreprise"
               && demande == $"CNI|V|0|NOUVELLE ENTREPRISE BANC|{IdV2Agent}" && journal == "1",
            $"cree comme NéoRIG : {Dit(cree)} ; non-inscrit, entreprise, adresse : {ligneNi} ; etablissement : {etablissement} ; demande : {demande} ; "
            + $"journal : {journal} (avant {avant}, apres {await Ecrit()})");

        // --- 2. REPRIS : un non-inscrit porte deja ce SIREN -- le principal, pas le plus ancien --, rien n'est ecrit ; son entreprise porte aussi
        // ce SIREN, et la reprise passe avant le refus. Rejouer la commande deja creee reprend son non-inscrit : jamais de doublon.
        avant = await Ecrit();
        var repris = await Creer(3188602);
        var rejoue = await Creer(3188601);
        var apres = await Ecrit();
        Exiger(repris.Statut == HttpStatusCode.OK && repris.R is { Fait: true, Message: "Non-inscrit déjà connu pour ce SIREN : il est repris, rien n'a été créé." }
               && NonInscritCree.Lire(repris.R.Ids) == new NonInscritCree(3188202, "2020NI00002", Repris: true, PersonneMoraleSupposee: false)
               && NonInscritCree.Lire(rejoue.R.Ids) == new NonInscritCree(id, "2025NI00263", Repris: true, PersonneMoraleSupposee: false)
               && apres == avant,
            $"repris sans ecriture, le principal d'abord : {Dit(repris)} ; la commande creee rejouee : {Dit(rejoue)} (avant {avant}, apres {apres})");

        // --- 3. REFUS SIREN DÉJÀ CONNU : un dossier RCS, puis une entreprise, le portent sans non-inscrit.
        avant = await Ecrit();
        var dossier = await Creer(3188603);
        var entreprise = await Creer(3188604);
        apres = await Ecrit();
        Exiger(dossier.Statut == HttpStatusCode.UnprocessableEntity && dossier.R is { Fait: false, Message: CreationNonInscritCommandesWeb.SirenDejaConnu }
               && entreprise.Statut == HttpStatusCode.UnprocessableEntity && entreprise.R.Message == CreationNonInscritCommandesWeb.SirenDejaConnu
               && apres == avant,
            $"refus, SIREN deja connu d'un dossier RCS ({Dit(dossier)}) et d'une entreprise ({Dit(entreprise)}), rien d'ecrit (avant {avant}, apres {apres})");

        // --- 4. REFUS ADRESSE ABSENTE : le flux n'a que la livraison.
        avant = await Ecrit();
        var sansAdresseFlux = await Creer(3188605);
        apres = await Ecrit();
        Exiger(sansAdresseFlux.Statut == HttpStatusCode.UnprocessableEntity
               && sansAdresseFlux.R.Message == "La commande ne porte pas d'adresse d'entreprise : le non-inscrit ne peut pas être créé." && apres == avant,
            $"refus sans adresse de l'entreprise, la livraison n'en tient pas lieu : {Dit(sansAdresseFlux)} (avant {avant}, apres {apres})");

        // --- 5. REFUS SIREN INVALIDE : huit chiffres et une lettre.
        avant = await Ecrit();
        var invalide = await Creer(3188606);
        apres = await Ecrit();
        Exiger(invalide.Statut == HttpStatusCode.UnprocessableEntity && invalide.R.Message == "Le SIREN de la commande doit comporter 9 chiffres."
               && apres == avant,
            $"refus d'un SIREN invalide : {Dit(invalide)} (avant {avant}, apres {apres})");

        // --- 6. SANS SIREN : cree, personne morale supposee et dite ; SANS CODE POSTAL : refuse avant toute ecriture, le numero RGNI non consomme.
        var sansSiren = await Creer(3188607);
        var pm = NonInscritCree.Lire(sansSiren.R.Ids);
        var sirenPm = await Valeur($"SELECT CONCAT(ISNULL(NINSC_NUM_SIREN, '(null)'), '|', CAST(NINSC_PM AS int)) FROM v2.NON_INSCRIT WHERE NINSC_ID_NINSC = {pm?.Id ?? 0}");
        avant = await Ecrit();
        var sansCp = await Creer(3188608);
        apres = await Ecrit();
        Exiger(sansSiren.Statut == HttpStatusCode.OK && pm is { Numero: "2025NI00264", Repris: false, PersonneMoraleSupposee: true } && sirenPm == "(null)|1"
               && sansSiren.R.Message == "Non-inscrit créé. Sans SIREN, le non-inscrit est enregistré comme personne morale : vérifiez ce point."
               && sansCp.Statut == HttpStatusCode.UnprocessableEntity
               && sansCp.R.Message == "L'adresse de l'entreprise est incomplète (ville ou code postal manquant) : le non-inscrit n'est pas créé." && apres == avant,
            $"sans SIREN, personne morale supposee : {Dit(sansSiren)} ({sirenPm}) ; sans code postal : {Dit(sansCp)} (avant {avant}, apres {apres})");

        await EcranAsync(exiger, app, s => Sql(s), Commande, Ecrit, Valeur);
    }

    /// <summary>
    /// 7. L'ÉCRAN (lot 3 du plan-0bad6f9f) : « Créer le non-inscrit… » de l'encart « Que faire ? », joue par le pont comme React l'appelle
    /// (EcranCommandesWeb.AgirAsync), sur ce serveur et cette base. Trois commandes que rien ne rattache, aux noms et SIREN loin de tout le
    /// jeu (les propositions ne leur trouvent rien de probable) : l'une a l'adresse de l'entreprise dans son flux, l'autre un SIREN de huit
    /// chiffres et une lettre (le serveur refuse), la derniere n'a que la livraison. L'ENTREE QUI REND CHAQUE PARTIE ROUGE : sans le geste,
    /// rien n'est cree ni retenu ; sans la confirmation, « Créer » partirait seul ; sans l'adresse du flux, le bouton s'offrirait.
    /// </summary>
    private static async Task EcranAsync(Action<bool, string> exiger, WebApplication app, Func<string, Task> sql,
                                         Func<int, string?, string, (string?, string?, string?)?, Task> commande, Func<Task<string>> ecrit, Func<string, Task<string>> valeur)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "creer le non-inscrit, a l'ecran : " + quoi);
        // Les tables V2 que la recherche du debiteur lit en plus (LectureEntreprisesRequi.cs), aux types de BaseAutomate.cs : sans elles, elle
        // tombe en panne (500), et une recherche en panne ne dit pas que la personne est inconnue du greffe -- l'encart ne s'offrirait pas.
        // Et le type d'inscription du flux (typePrivilege 01) : sans lui, Valider resterait ferme sur « Aucun type d'inscription » (7d).
        await sql("""
            CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEINSCRI_LIBELLE_ECRAN varchar(35) NOT NULL,
                R_TYPEINSCRI_PARIS varchar(16) NULL);
            INSERT INTO v2.TYPE_INSCRIPTION VALUES ('N', 'Nantissement fonds de commerce', '01');
            CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL, DBEND_ID_ADRBS int NULL,
                DBEND_DESIGNATION varchar(128) NULL, DBEND_NUM_SIREN varchar(10) NULL, DBEND_DENOMINATION varchar(max) NULL);
            CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_RDTTL int NOT NULL PRIMARY KEY, RDTTL_ID_INSCR int NULL, RDTTL_DATE_RADIATION datetime NULL);
            CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_NON_DIFFUSABLE bit NULL,
                PRCLL_ID_NINSC int NULL, PRCLL_ETAT_PC varchar(1) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL);
            CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
            """);
        await commande(3188611, "527700009", "ZEPHYR ATELIER", ("8 RUE DE L'ATELIER", "38000", "GRENOBLE"));
        await commande(3188612, "63310000X", "QUARTZ MOTIF", ("9 RUE DU QUARTZ", "38000", "GRENOBLE"));
        await commande(3188613, "741200000", "OPALE BOUTIQUE", null);
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        try
        {
            Task<VueCommandesWeb> Geste(string geste, object? v = null)
                => EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, geste, JsonSerializer.SerializeToElement(v));
            static string Lu(VueCommandesWeb v) => $"encart {v.Panneau?.Rapprochement?.RienNeCorrespond}, creation {v.Panneau?.Rapprochement?.Creation}, "
                + $"retenu « {v.Panneau?.Rapprochement?.Retenue?.Code} », sortie « {v.Panneau?.Pied?.Sortie} », message « {v.Message?.Texte} », "
                + $"recherche « {v.Panneau?.Rapprochement?.Message} », {v.Panneau?.Rapprochement?.Propositions.Length} proposition(s), "
                + $"pourquoi « {v.Panneau?.Rapprochement?.Pourquoi} »";

            // --- 7a. L'ENCART : ce que la confirmation montrera (la denomination, le SIREN, l'adresse de l'ENTREPRISE, pas la livraison a PARIS),
            //     « Créer le non-inscrit… » offert, et la phrase sous Valider, courte : creer le non-inscrit, ou rejeter (decision du chef, lot 4).
            var ouverte = await Geste("Choisir", 3188611);
            Exiger(ouverte.Panneau is { Rapprochement: { RienNeCorrespond: true, ARetenue: false,
                       Creation: { Denomination: "ZEPHYR ATELIER", Siren: "527 700 009", Adresse: "8 RUE DE L'ATELIER 38000 GRENOBLE", Motif: null, Ouverte: false, Refus: null } },
                       Pied.Sortie: "Ce débiteur n'est pas connu du greffe : créez le non-inscrit, ou rejetez la commande." },
                $"rien ne correspond, la creation s'offre avec ce qu'elle ecrira ({Lu(ouverte)})");

            // --- 7b. RIEN SANS « Créer » : « Créer » sans confirmation ouverte ne part pas ; la confirmation s'ouvre, puis « Annuler » la ferme.
            var avant = await ecrit();
            var sansConfirmation = await Geste("CreerNonInscrit");
            var confirmation = await Geste("OuvrirCreationNonInscrit");
            var annulee = await Geste("AnnulerCreationNonInscrit");
            var apres = await ecrit();
            Exiger(sansConfirmation.Panneau?.Rapprochement is { ARetenue: false, Creation.Ouverte: false }
                   && confirmation.Panneau?.Rapprochement?.Creation is { Ouverte: true }
                   && annulee.Panneau?.Rapprochement is { ARetenue: false, RienNeCorrespond: true, Creation.Ouverte: false } && apres == avant,
                $"« Créer » sans confirmation, puis Annuler : rien d'ecrit, rien de retenu (avant {avant}, apres {apres} ; {Lu(annulee)})");

            // --- 7c. CRÉER : le non-inscrit est ecrit (le numero suivant de l'annee WINS), RETENU comme debiteur -- la cle de la base, le dossier
            //     de l'escalier fait --, l'encart et la phrase sous Valider s'effacent ; le message est celui de NéoRIG, au mot pres et sans numero
            //     (Libelles.resx:581-592) : le numero se lit dans la ligne retenue (Retenue.Code).
            await Geste("OuvrirCreationNonInscrit");
            var creee = await Geste("CreerNonInscrit");
            apres = await ecrit();
            var ligne = await valeur("""
                SELECT CONCAT(NINSC_ID_NINSC, '|', NINSC_NUM_NON_INSCRIT, '|', NINSC_NUM_SIREN, '|', NINSC_DENOMINATION, '|', a.NomVoie, ' ', a.CodePostal, ' ', a.Localite)
                FROM v2.NON_INSCRIT AS n JOIN rcs.Identite AS e ON e.Id = n.NINSC_ID_RPRTR JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
                WHERE n.NINSC_NUM_SIREN = '527700009'
                """);
            var id = ligne.Split('|')[0];
            Exiger(creee.Message is { Severite: "succes", Texte: "Non-inscrit créé. Le non-inscrit créé est la cible du rattachement." }
                   && creee.Panneau is { Rapprochement: { ARetenue: true, RienNeCorrespond: false, Creation: null, Retenue.Code: "2025NI00265" } r, Pied.Sortie: null }
                   && r.Face?.Dossier.Cle == $"N{id}" && creee.Panneau.Etapes.FirstOrDefault() is { Faite: true }
                   && ligne == $"{id}|2025NI00265|527700009|ZEPHYR ATELIER|8 RUE DE L'ATELIER 38000 GRENOBLE" && apres != avant,
                $"« Créer » : cree en base et retenu ({ligne} ; cle comparee « {creee.Panneau?.Rapprochement?.Face?.Dossier.Cle} », "
                + $"marche du dossier {creee.Panneau?.Etapes.FirstOrDefault()} ; {Lu(creee)})");

            // --- 7d. LA CIBLE DE LA COMMANDE : la liste relue de la base (le filtre rapide sur sa reference, puis efface : elle reste au tableau)
            //     et la commande rouverte apres une autre, le non-inscrit cree reste retenu -- comme un dossier par « Retenir », jusqu'a Valider
            //     (Recharger) -- et Valider l'enverrait comme non-inscrit de la commande (RoutesTraitementCommandesWeb.ChampNonInscrit, son id).
            await Geste("FiltrerRapide", "CNI-3188611");
            await Geste("FiltrerRapide", "");
            await Geste("Choisir", 3188613);
            var relue = await Geste("Choisir", 3188611);
            var valider = EcranCommandesWeb.Sessions.Lire(vue.Session).ValidationEnBase("Decider", JsonSerializer.SerializeToElement("Valider"));
            Exiger(relue.Lignes.Any(l => l.Id == 3188611)
                   && relue.Panneau?.Rapprochement is { ARetenue: true, RienNeCorrespond: false, Retenue.Code: "2025NI00265", Face.Dossier.Cle: var cle } && cle == $"N{id}"
                   && valider is { Ids: ["3188611"] } && valider.Valeurs.GetValueOrDefault(RoutesTraitementCommandesWeb.ChampNonInscrit) == id
                   && !valider.Valeurs.ContainsKey(RoutesTraitementCommandesWeb.ChampDossier),
                $"la commande relue a pour cible le non-inscrit cree N{id}, celui que Valider envoie (Valider : "
                + $"{(valider is null ? "ferme" : string.Join(", ", valider.Valeurs.Select(kv => $"{kv.Key}={kv.Value}")))}, "
                + $"blocage « {relue.Panneau?.Pied?.Blocage} » ; {Lu(relue)})");

            // --- 7e. REFUSÉ : le SIREN de huit chiffres et une lettre -- le message de NéoRIG reste dans l'encart, rien n'est ecrit ni retenu.
            await Geste("Choisir", 3188612);
            await Geste("OuvrirCreationNonInscrit");
            avant = await ecrit();
            var refusee = await Geste("CreerNonInscrit");
            apres = await ecrit();
            Exiger(refusee.Panneau?.Rapprochement is { ARetenue: false, RienNeCorrespond: true,
                       Creation: { Ouverte: false, Refus: "Le SIREN de la commande doit comporter 9 chiffres." } } && apres == avant,
                $"refuse : le message de NéoRIG dans l'encart, rien d'ecrit (avant {avant}, apres {apres} ; {Lu(refusee)})");

            // --- 7f. SANS ADRESSE DE L'ENTREPRISE (la livraison seule) : le bouton porte le refus de NéoRIG, la confirmation ne s'ouvre pas, rien ne part.
            var sansAdresse = await Geste("Choisir", 3188613);
            avant = await ecrit();
            var essai = await Geste("OuvrirCreationNonInscrit");
            var force = await Geste("CreerNonInscrit");
            apres = await ecrit();
            Exiger(sansAdresse.Panneau is { Rapprochement.Creation: { Motif: NonInscritCree.AdresseRequise, Adresse: "—" },
                                            Pied.Sortie: "Ce débiteur n'est pas connu du greffe : créez le non-inscrit dans RIG V2, ou rejetez la commande." }
                   && essai.Message?.Texte == NonInscritCree.AdresseRequise && essai.Panneau?.Rapprochement?.Creation?.Ouverte == false
                   && force.Panneau?.Rapprochement?.ARetenue == false && apres == avant,
                $"sans adresse de l'entreprise : desactive, motif en bulle, rien d'ecrit (avant {avant}, apres {apres} ; {Lu(sansAdresse)})");

            // --- 7g. L'ENCART NE TAIT QUE SON DOUBLON (objection du juge final du plan) : la phrase de la recherche qu'il redit n'est pas dans la
            //     vue ; une recherche a la main -- « Chercher autrement », champs vides, puis un SIREN mal tape -- repond, encart toujours la.
            var redite = await Geste("Choisir", 3188612);
            await Geste("Basculer", "RechercheRapprochementOuverte");
            await Geste("Texte", new { champ = "RechSiren", valeur = "" });
            await Geste("Texte", new { champ = "RechRaison", valeur = "" });
            var vide = await Geste("RelancerRapprochement");
            await Geste("Texte", new { champ = "RechSiren", valeur = "12AB" });
            var malTape = await Geste("RelancerRapprochement");
            Exiger(redite.Panneau?.Rapprochement is { RienNeCorrespond: true, Message: null }
                   && vide.Panneau?.Rapprochement is { RienNeCorrespond: true,
                          Message: "Saisissez un SIREN, une raison sociale ou une adresse (voie ou ville), puis lancez la recherche." }
                   && malTape.Panneau?.Rapprochement is { RienNeCorrespond: true,
                          Message: "« 12AB » n'est pas un SIREN (9 chiffres au plus) : il n'est pas utilisé." },
                $"l'encart tait son doublon, pas la recherche a la main (choisie : {Lu(redite)} ; vide : {Lu(vide)} ; SIREN mal tape : {Lu(malTape)})");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }
    }
}
