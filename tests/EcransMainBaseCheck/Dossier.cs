using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

/// <summary>
/// Le banc d'UN DOSSIER RCS PAR SON NUMÉRO (Serveur/Socle/EcransMain/LectureDossier.cs, plan-000b8029, lot 3, 17/12/2026).
///
/// <see cref="JouerAsync"/> : une base à lui, chaque règle avec sa ligne retenue et sa jumelle écartée (le siège supprimé, l'inscrit
/// remplacé, l'établissement d'un autre ressort) ; puis la route et le pont.
///
/// <see cref="ComparerCopieAsync"/> : « EcransMainBaseCheck.exe dossier-copie [numéro...] », sur les données de développement de ce poste.
/// En face de ce que la page montre, un SELECT écrit à part sur la copie de RIG_DEV, aux tables de RIG v2. Les dossiers témoins du plan
/// sont montrés champ par champ ; puis 400 autres dossiers sont comparés sans être montrés. Sort 1 s'il y a un écart.
/// </summary>
internal sealed class BancDossier(Action<bool, string> exiger, string racine, string connexionCommune, ClientServeur client, HttpClient http, JsonSerializerOptions json, string agent)
{
    private const string Greffe = "9214", GreffeAbsent = "9299";

    private static async Task<SqlConnection> OuvrirAsync(string connexion)
    {
        var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        return cn;
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }

    // Les tables de RIG v2 que la lecture touche, aux types de RIG_DEV, réduites à ses colonnes.
    private const string Tables = """
        CREATE TABLE v2.INSCRIT_PM (INSPM_ID_INSPM int NOT NULL PRIMARY KEY, INSPM_ID_DSRCS int NULL, INSPM_DENOMINATION_STATUT varchar(max) NULL,
            INSPM_DENOMINATION_USAGE varchar(max) NOT NULL, INSPM_SIGLE varchar(128) NULL, INSPM_NOM_COMMERCIAL varchar(2048) NULL, INSPM_FORME_JURIDIQUE_UTI varchar(10) NOT NULL);
        CREATE TABLE v2.INSCRIT_PP (INSPP_ID_INSPP int NOT NULL PRIMARY KEY, INSPP_ID_DSRCS int NULL, INSPP_ID_ADRBS int NULL, INSPP_CIVILITE varchar(7) NOT NULL,
            INSPP_PATRONYME varchar(70) NOT NULL, INSPP_PRENOMS_ETAT_CIVIL varchar(70) NOT NULL, INSPP_NOM_USAGE varchar(70) NULL, INSPP_PRENOM_USAGE varchar(70) NULL,
            INSPP_NOM_COMMERCIAL varchar(512) NULL, INSPP_DATE_NAISSANCE datetime NULL, INSPP_LIEU_NAISSANCE varchar(50) NULL, INSPP_DEPARTEMENT_NAISS varchar(3) NULL,
            INSPP_PAYS varchar(3) NULL, INSPP_NATIONALITE varchar(15) NULL);
        CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_DSRCS int NULL, ETBLS_TYPE_ADRESSE varchar(10) NULL, ETBLS_NUM_ORDRE int NOT NULL,
            ETBLS_SUPPRIME bit NOT NULL, ETBLS_CODE_GREFFE varchar(4) NULL, ETBLS_ID_ADRBS int NULL, ETBLS_ID_ACTVT int NULL, ETBLS_DATE_DEBUT datetime NULL,
            ETBLS_NOM_COMMERCIAL varchar(2048) NULL, ETBLS_ENSEIGNE varchar(512) NULL, ETBLS_ORIGINE_FONDS varchar(5) NULL, ETBLS_MODE_EXPLOITATION varchar(5) NULL);
        CREATE TABLE v2.ACTIVITE (ACTVT_ID_ACTVT int NOT NULL PRIMARY KEY, ACTVT_ID_DSRCS int NULL, ACTVT_ACTIVITE_DECLAREE varchar(max) NULL, ACTVT_DATE_DEBUT datetime NULL,
            ACTVT_CODE_NAF varchar(6) NULL, ACTVT_SUPPRIM_DATE_FIN datetime NULL);
        CREATE TABLE v2.CAPITAL (CPTL_ID_CPTL int NOT NULL PRIMARY KEY, CPTL_ID_INSPM int NULL, CPTL_MONNAIE varchar(3) NULL, CPTL_MONTANT money NULL, CPTL_VARIABLE bit NULL,
            CPTL_DATE_EFFET datetime NULL);
        CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NULL, DRGNT_DATE_ENTREE datetime NULL,
            DRGNT_NUM_SIREN varchar(9) NULL, DRGNT_NUM_ORDRE int NULL, DRGNT_SUPPRIME bit NOT NULL);
        CREATE TABLE v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_FONCTIONDI_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_FORMEJURID_LIBELLE_ECRAN varchar(35) NULL, R_FORMEJURID_SIEGE_ETRANGER varchar(1) NULL);
        CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_PAYS_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.NATIONALITE (R_NATIONALIT_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_NATIONALIT_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY, R_CIVILITE_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.ORIGINE_FONDS (R_ORIGINEFON_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ORIGINEFON_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.MODE_EXPLOITATION (R_MODEEXPLOI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_MODEEXPLOI_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NULL);
        CREATE TABLE v2.INFO_GREFFE (CODE_GREFFE varchar(4) NOT NULL PRIMARY KEY, CODE_GREFFE_POURADRESSE varchar(4) NULL);
        CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_NOM_GREFFE varchar(100) NULL, R_CODEGREFFE_VILLE varchar(50) NULL,
            R_CODEGREFFE_NUM_VOIE varchar(10) NULL, R_CODEGREFFE_COMPLEMENT_NO varchar(5) NULL, R_CODEGREFFE_TYPE_VOIE varchar(5) NULL, R_CODEGREFFE_NOM_VOIE varchar(50) NULL,
            R_CODEGREFFE_BOITE_POSTALE varchar(7) NULL, R_CODEGREFFE_SUITE_ADRESSE varchar(50) NULL, R_CODEGREFFE_CODE_POSTAL varchar(10) NULL,
            R_CODEGREFFE_LOCALITE_POSTALE varchar(50) NULL, R_CODEGREFFE_CEDEX varchar(5) NULL);
        """;

    // Les dossiers (même identifiant que leur entreprise) : 1 société au siège ici ; 2 personne physique ; 3 immatriculation secondaire, siège à
    // Lyon ; 4 radié, sans établissement ; 5 agent commercial ; 6 société étrangère ; 7 sans inscrit. Une jumelle écartée le dit sur sa ligne.
    private const string Lignes = """
        INSERT INTO v2.INFO_GREFFE VALUES ('9995', '9214');
        INSERT INTO v2.CODE_GREFFE VALUES
            ('9214', 'Greffe du Tribunal de Commerce du Banc', 'Le Banc', NULL, NULL, 'PL', 'du Palais - CS 1', NULL, NULL, '38019', 'LE BANC', '1'),
            ('6901', 'Greffe du Tribunal de Commerce de Lyon', 'Lyon', '44', NULL, 'R', 'de Bonnel', NULL, NULL, '69433', 'LYON', '.');
        INSERT INTO v2.TYPE_VOIE VALUES ('R', 'Rue'), ('PL', 'Place');
        INSERT INTO v2.PAYS VALUES ('FRA', 'France'), ('DZA', 'Algérie'), ('GBR', 'Royaume-Uni');
        INSERT INTO v2.NATIONALITE VALUES ('DZA', 'algérien');
        INSERT INTO v2.CIVILITE VALUES ('PM', 'Personne Morale'), ('MME', 'Madame'), ('MR', 'Monsieur');
        INSERT INTO v2.FORME_JURIDIQUE_UTI VALUES ('AS', 'Sté par actions simplifiée', '0'), ('DE', 'Sté de droit étranger', '1'), ('PP', 'Personne Physique', '0');
        INSERT INTO v2.ORIGINE_FONDS VALUES ('C', 'Création');
        INSERT INTO v2.MODE_EXPLOITATION VALUES ('D', 'Exploitation directe');
        INSERT INTO v2.FONCTION_DIRIGEANT VALUES ('PRPM', 'Président');
        SET IDENTITY_INSERT rec.Adresse ON;
        INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, BoitePostale, SuiteAdresse, Cedex, PreAdresse) VALUES
            (1, '3', 'bis', 'R', 'Blanc Fontaine', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),
            (2, '9', NULL, 'R', 'Aimé Requet', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL),
            (3, '1', NULL, 'PL', 'Bellecour', '69002', 'LYON', 'FRA', '1', '12', 'Bâtiment B', '.', 'Chez Durand'),
            (4, '10', NULL, NULL, 'Downing Street', 'SW1A', 'LONDON', 'GBR', '1', NULL, NULL, NULL, NULL),
            (5, '99', NULL, 'R', 'du mauvais choix', '38000', 'GRENOBLE', 'FRA', '1', NULL, NULL, NULL, NULL);
        SET IDENTITY_INSERT rec.Adresse OFF;
        SET IDENTITY_INSERT rec.Entreprise ON;
        INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, Patronyme, Prenom, FormeJuridique, EtatInfo, FicheSommaire) VALUES
            (1, '908738420', 'PM', 'ANCIEN NOM', NULL, NULL, 'AS', 'C', 0), (2, '107492001', 'MME', 'HADDAD Lina', 'HADDAD', 'Lina', 'PP', 'C', 0),
            (3, '392000111', 'PM', 'SECONDAIRE', NULL, NULL, 'AS', 'C', 0), (4, '439000222', 'PM', 'RADIEE', NULL, NULL, 'AS', 'C', 0),
            (5, '500000005', 'MR', 'AGENT Paul', 'AGENT', 'Paul', 'PP', 'C', 0), (6, '600000006', 'PM', 'LIMITED', NULL, NULL, 'DE', 'C', 0),
            (7, '', 'PM', 'SANS INSCRIT', NULL, NULL, NULL, 'C', 0);
        SET IDENTITY_INSERT rec.Entreprise OFF;
        SET IDENTITY_INSERT rec.DossierRcs ON;
        INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, NumeroAnterieur, DateCessation, DateRadiation, MotifImmatriculation,
            ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl,
            AutoEntrepreneurRegularise)
            SELECT Id, Id, CASE Id WHEN 2 THEN 'A1' WHEN 3 THEN 'B2' WHEN 5 THEN 'AC' ELSE 'B1' END,
                   CASE Id WHEN 2 THEN '2026A00002' WHEN 5 THEN '2015AC0005' ELSE '2022B0000' + CONVERT(varchar, Id) END, Siren, DATEADD(day, Id, '20220102'),
                   CASE Id WHEN 1 THEN '2019B00712' END, CASE Id WHEN 4 THEN '20240630' END, CASE Id WHEN 4 THEN '20250701' END, 'C', 0, 0, '20260507', '1', 'C', 0, 0, 0, 0, 0, 0, 0
            FROM rec.Entreprise;
        SET IDENTITY_INSERT rec.DossierRcs OFF;
        INSERT INTO v2.INSCRIT_PM VALUES (10, 1, NULL, 'NOM REMPLACE', 'OLD', NULL, 'AS'),   -- écarté : remplacé par 11, plus récent
            (11, 1, NULL, 'ZEIT', 'ZT', NULL, 'AS'), (13, 3, NULL, 'SECONDAIRE', NULL, NULL, 'AS'), (14, 4, NULL, 'RADIEE', NULL, NULL, 'AS'), (16, 6, NULL, 'LIMITED', NULL, NULL, 'DE');
        INSERT INTO v2.INSCRIT_PP VALUES (20, 2, 5, 'MME', 'BENALI', 'Lina Sarah', 'HADDAD', 'Lina', 'Chez Lina', '19900412', 'ORAN', NULL, 'DZA', 'DZA'),
            (25, 5, 2, 'MR', 'AGENT', 'Paul', NULL, NULL, NULL, NULL, 'GRENOBLE', '38', 'FRA', NULL),
            (21, 1, 5, 'MR', 'FANTOME', 'Dossier', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);   -- écarté : la personne morale du dossier 1 prime
        INSERT INTO v2.ACTIVITE VALUES (30, 1, NULL, NULL, '1071D', NULL), (31, NULL, 'Pâtisserie', NULL, '1071D', NULL), (32, NULL, 'Livraison de repas', NULL, '5320Z', NULL),
            (33, 2, NULL, NULL, '5320Z', NULL);
        INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_NUM_ORDRE, ETBLS_SUPPRIME, ETBLS_CODE_GREFFE, ETBLS_ID_ADRBS, ETBLS_ID_ACTVT,
            ETBLS_DATE_DEBUT, ETBLS_NOM_COMMERCIAL, ETBLS_ENSEIGNE, ETBLS_ORIGINE_FONDS, ETBLS_MODE_EXPLOITATION) VALUES
            (40, 1, 'SPM', 1, 1, '9214', 5, NULL, NULL, NULL, NULL, NULL, NULL),           -- écarté : siège supprimé
            (41, 1, 'SPM', 1, 0, '9214', 1, NULL, NULL, NULL, NULL, NULL, NULL),
            (42, 1, 'EC', 1, 0, '9214', 5, NULL, NULL, NULL, NULL, NULL, NULL),            -- écarté : complémentaire, après le principal
            (43, 1, 'EPM', 2, 0, NULL, 1, 31, '20220103', 'Zeit pâtisserie', 'ZEIT', 'C', 'D'),
            (44, 1, 'EPM', 1, 0, '6901', 5, NULL, NULL, 'Ailleurs', NULL, NULL, NULL),     -- écarté : dans le ressort d'un autre greffe
            (45, 2, 'EPP', 1, 0, '9214', 2, 32, '20260720', NULL, NULL, 'C', 'D'),
            (46, 3, 'HRM', 1, 0, '6901', 3, NULL, NULL, NULL, NULL, NULL, NULL), (47, 3, 'ESM', 1, 0, '9214', 2, NULL, '20100101', NULL, NULL, NULL, NULL),
            (48, 5, 'APA', 1, 0, '9214', 2, NULL, NULL, NULL, NULL, NULL, NULL), (49, 6, 'SPM', 1, 0, '9999', 4, NULL, NULL, NULL, NULL, NULL, NULL),
            (50, 6, 'EPM', 1, 0, '9214', 2, NULL, NULL, NULL, NULL, NULL, NULL);
        INSERT INTO v2.CAPITAL VALUES (60, 11, 'EUR', 1000, 0, NULL);
        INSERT INTO v2.DIRIGEANT VALUES (70, 1, 'PRPM', '20220103', NULL, 1, 0);
        """;

    public async Task JouerAsync()
    {
        await using var b = await BaseJetable.CreerAsync("EcrMainDossier");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = await OuvrirAsync(b.Connexion);
        await ExecuterAsync(cn, Tables);
        await ExecuterAsync(cn, Lignes);
        Task<DossierLu?> Lire(string numero) => LectureDossier.LireAsync(cn, Greffe, numero, CancellationToken.None);

        var zeit = (await Lire("2022 b 00001"))!;
        exiger(zeit is { Id: 1, Numero: "2022B00001", Siren: "908738420", Designation: "ZEIT", Complement: { Physique: null, Registre: "RCS", Secondaire: false, VilleRegistre: "Le Banc" } },
            $"dossier : trouvé par son numéro espacé, au nom de son inscrit le plus récent ({zeit.Numero} {zeit.Designation})");
        exiger(zeit.Identite == new IdentiteDossierLue("Sté par actions simplifiée", "ZT", "", "Personne Morale", "3 bis Rue Blanc Fontaine 38000 GRENOBLE", "2019B00712",
                                                       new DateTime(2022, 1, 3), null, null, new DateTime(2026, 5, 7)),
            $"dossier : l'identité d'une société est celle de son siège vivant, la voie en toutes lettres ({zeit.Identite})");
        exiger(zeit.Complement.Etablissement == new EtablissementLu("3 bis Rue Blanc Fontaine 38000 GRENOBLE", "Zeit pâtisserie", "ZEIT", "Pâtisserie", new DateTime(2022, 1, 3), "Création", "Exploitation directe"),
            $"dossier : l'établissement principal, ni le complémentaire ni celui d'un autre ressort ({zeit.Complement.Etablissement})");
        exiger(zeit.Complement.Greffe == new GreffeLu("Greffe du Tribunal de Commerce du Banc", "Le Banc", "Place du Palais - CS 1 38019 LE BANC CEDEX 1"),
            $"dossier : le greffe en tête est celui de la base ({zeit.Complement.Greffe})");
        string Kbis(DossierLu d, string libelle) => d.Kbis.Champs.Single(c => c.Libelle == libelle).Valeur;
        exiger(zeit.Kbis.Titre == "Extrait Kbis" && (Kbis(zeit, "SIREN"), Kbis(zeit, "Capital"), Kbis(zeit, "Qualité du dirigeant"), Kbis(zeit, "Code NAF")) == ("908 738 420", "1000.00", "Président", "1071D"),
            "dossier : la section de l'extrait est celle de l'édition interne d'un Kbis");

        var lina = (await Lire("2026A00002"))!;
        exiger(lina.Designation == "HADDAD Lina"
               && lina.Complement.Physique == new PersonnePhysiqueLue("BENALI Lina Sarah", "HADDAD", "le 12/04/1990 à ORAN (Algérie)", "algérien", "99 Rue du mauvais choix 38000 GRENOBLE")
               && lina.Identite is { Civilite: "Madame", NomCommercial: "Chez Lina", Adresse: "9 Rue Aimé Requet 38000 GRENOBLE", FormeJuridique: "Personne Physique" }
               && lina.Complement.Etablissement?.Activite == "Livraison de repas",
            $"personne physique : désignée par son nom d'usage, à l'adresse de son établissement et non de son domicile ({lina.Designation}, {lina.Complement.Physique})");

        var secondaire = (await Lire("2022B00003"))!;
        exiger(secondaire.Complement is { Secondaire: true, VilleRegistre: "Lyon", Greffe.Ville: "Le Banc", AdresseSiege: "Chez Durand 1 Place Bellecour BP 12 Bâtiment B 69002 LYON CEDEX" }
               && secondaire.Identite.Adresse == "9 Rue Aimé Requet 38000 GRENOBLE",
            $"immatriculation secondaire : la ville du greffe du siège, l'adresse de l'établissement d'ici ({secondaire.Complement.VilleRegistre}, {secondaire.Complement.AdresseSiege})");
        var radiee = (await Lire("2022B00004"))!;
        exiger(radiee.Identite is { Adresse: "", Cessation: not null } && radiee.Identite.Radiation == new DateTime(2025, 7, 1) && radiee.Complement.Etablissement is null,
            "dossier radié, sans établissement : sa date, une adresse vide");
        var agentCommercial = (await Lire("2015AC0005"))!;
        exiger(agentCommercial is { Designation: "AGENT Paul", Complement: { Registre: "RSAC", Physique.Naissance: "à GRENOBLE (38)" } } && agentCommercial.Identite.Adresse.StartsWith("9 Rue", StringComparison.Ordinal),
            "agent commercial : son registre, son adresse professionnelle");
        var etrangere = (await Lire("2022B00006"))!;
        exiger(etrangere.Identite.Adresse == "9 Rue Aimé Requet 38000 GRENOBLE" && etrangere.Complement.AdresseSiege == "10 Downing Street SW1A LONDON Royaume-Uni",
            $"société au siège étranger : l'établissement d'ici, pas Londres ({etrangere.Identite.Adresse})");
        exiger(await Lire("2022B00007") is { Designation: "SANS INSCRIT", Siren: "", Identite: { FormeJuridique: "", Adresse: "" }, Complement.Physique: null },
            "dossier sans inscrit : le nom de la fiche d'entreprise, le reste vide");
        exiger(await Lire("2026B09999") is null && await Lire("2023RJ0021") is null, "un numéro que la base n'a pas : aucun dossier");

        // ---- La route et le pont, au nom d'un agent admis.
        var serveur = new SqlConnectionStringBuilder(b.Connexion);
        await using (var commune = await OuvrirAsync(connexionCommune))
            await ExecuterAsync(commune, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@g, 'DOSSIERS', @s, 'AUCUNE', @b, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@g", Greffe), ("@s", serveur.DataSource), ("@b", serveur.InitialCatalog));
        await ExecuterAsync(cn, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'DOSSIERS', N'Dossiers');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc des dossiers');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 1, @a, 'BANC', 'Dossiers', 'BANCDOSS', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<DossierDemande>(RoutesDossier.Pour(Greffe, "2022 B 00001"), json))!.Dossier;
        exiger(parRoute is { Designation: "ZEIT" } && parRoute.Identite == zeit.Identite && parRoute.Complement.Greffe == zeit.Complement.Greffe, "route d'un dossier : ce que lit la lecture, sous le greffe de l'adresse");
        exiger((await http.GetFromJsonAsync<DossierDemande>(RoutesDossier.Pour(Greffe, "2026B09999"), json))!.Dossier is null, "route : un numéro inconnu n'est pas une panne, la réponse le dit");
        exiger((await http.GetAsync(RoutesDossier.Pour(GreffeAbsent, "2022B00001"))).StatusCode == HttpStatusCode.NotFound, "route : greffe absent -> 404, sans repli");
        exiger(await LectureEcransMain.LireAsync(client, Greffe, "ce dossier", (s, g) => s.LireAsync<DossierDemande>(RoutesDossier.Pour(g, "2026A00002"))) is { DuServeur: true, Valeur.Dossier.Designation: "HADDAD Lina" },
            "pont : la même lecture par le client de l'application");
        // La page elle-même, de son numéro à son extrait.
        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-dossierbase-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        try
        {
            await using var page = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
            page.Initialiser();
            page.Agir("ouvrirNumero", JsonSerializer.SerializeToElement("2022B00001"));
            await page.LectureDuDossier;
            var v = page.Vue().Dossier;
            exiger(v is { Objet: "ZEIT", Avis: null, Fiche: not null, Bandeau: null, Pieces: 1 } && v.Apercu?.Apercu?.Kbis is { GreffeLibelle: "Greffe du Tribunal de Commerce du Banc", VilleRcs: "Le Banc" } k
                   && k.Sections.SelectMany(s => s.Lignes).Any(l => l is { Titre: "Adresse du siège", Libelle: "3 bis Rue Blanc Fontaine 38000 GRENOBLE" }),
                $"la page, par la route et la base : {v?.Numero} {v?.Objet}, l'extrait au greffe de sa base");
        }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            File.Delete(etat);
        }
    }

    // ================= Face à la copie de RIG_DEV =================

    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Commune, string Greffe);

    /// <summary>Les dossiers témoins du plan, puis ce que la copie a d'autre : radiés (société, personne physique), immatriculation secondaire.</summary>
    private static readonly string[] Temoins = ["2022B00004", "2026A00932", "2022B00003", "2014B01417", "1990B00687", "2001B01015", "1994A00994", "1997B00271"];

    // Écrit à part de la lecture, sur les tables de RIG v2 : le siège vivant d'une société de type 1, sinon le premier établissement du ressort.
    // Debut : celui de l'établissement, à défaut celui de l'activité du dossier, que l'édition interne d'un Kbis imprime déjà.
    private const string RequeteV2 = """
        SELECT s.DSSRC_NUM_GESTION AS Numero, ISNULL(s.DSSRC_SIREN, '') AS Siren,
               CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL THEN pm.INSPM_DENOMINATION_USAGE
                    WHEN pp.INSPP_ID_INSPP IS NOT NULL THEN CONCAT(ISNULL(NULLIF(pp.INSPP_NOM_USAGE, ''), pp.INSPP_PATRONYME), ' ', ISNULL(NULLIF(pp.INSPP_PRENOM_USAGE, ''), pp.INSPP_PRENOMS_ETAT_CIVIL))
                    ELSE e.ENTRP_DESIGNATION END AS Nom,
               ISNULL((SELECT f.R_FORMEJURID_LIBELLE_ECRAN FROM dbo.FORME_JURIDIQUE_UTI AS f WHERE f.R_FORMEJURID_VALEUR = ISNULL(pm.INSPM_FORME_JURIDIQUE_UTI, e.ENTRP_FORME_JURIDIQUE_UTI)), '') AS Forme,
               ISNULL(CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL AND s.DSSRC_TYPE_RCS LIKE '_1' AND ISNULL(fj.R_FORMEJURID_SIEGE_ETRANGER, '0') = '0' THEN siege.Adresse ELSE premier.Adresse END, '') AS Adresse,
               CONVERT(varchar(10), s.DSSRC_DATE_IMMAT, 103) AS Immatriculation, ISNULL(CONVERT(varchar(10), s.DSSRC_DATE_RADIATION, 103), '') AS Radiation,
               ISNULL(siege.Adresse, '') AS Siege, ISNULL(premier.ETBLS_NOM_COMMERCIAL, '') AS Commercial, ISNULL(CONVERT(varchar(10), ISNULL(premier.ETBLS_DATE_DEBUT, act.ACTVT_DATE_DEBUT), 103), '') AS Debut,
               ISNULL(CONVERT(varchar(20), (SELECT TOP (1) c.CPTL_MONTANT FROM dbo.CAPITAL AS c WHERE c.CPTL_ID_INSPM = pm.INSPM_ID_INSPM ORDER BY c.CPTL_DATE_EFFET DESC, c.CPTL_ID_CPTL DESC)), '') AS Capital,
               ISNULL(act.ACTVT_CODE_NAF, '') AS Naf
        FROM dbo.DOSSIER_RCS AS s
        LEFT JOIN dbo.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = s.DSSRC_ID_RPRTR
        OUTER APPLY (SELECT TOP (1) * FROM dbo.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.DSSRC_ID_DSRCS ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) * FROM dbo.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = s.DSSRC_ID_DSRCS ORDER BY p.INSPP_ID_INSPP DESC) AS pp
        LEFT JOIN dbo.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
        OUTER APPLY (SELECT TOP (1) a.ACTVT_CODE_NAF, a.ACTVT_DATE_DEBUT FROM dbo.ACTIVITE AS a WHERE a.ACTVT_ID_DSRCS = s.DSSRC_ID_DSRCS AND a.ACTVT_SUPPRIM_DATE_FIN IS NULL
                     ORDER BY a.ACTVT_ID_ACTVT) AS act
        OUTER APPLY (SELECT TOP (1) ad.Adresse FROM dbo.ETABLISSEMENT AS x OUTER APPLY (/*adresse*/) AS ad
                     WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS AND x.ETBLS_SUPPRIME = 0 AND x.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND pm.INSPM_ID_INSPM IS NOT NULL
                     ORDER BY x.ETBLS_ID_ETBLS) AS siege
        OUTER APPLY (SELECT TOP (1) x.ETBLS_NOM_COMMERCIAL, x.ETBLS_DATE_DEBUT, ad.Adresse FROM dbo.ETABLISSEMENT AS x OUTER APPLY (/*adresse*/) AS ad
                     WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS AND x.ETBLS_SUPPRIME = 0 AND x.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM')
                           AND (x.ETBLS_CODE_GREFFE IS NULL OR x.ETBLS_CODE_GREFFE = (SELECT CODE_GREFFE_POURADRESSE FROM dbo.INFO_GREFFE))
                     ORDER BY CASE WHEN x.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN x.ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, x.ETBLS_NUM_ORDRE, x.ETBLS_ID_ETBLS) AS premier
        WHERE s.DSSRC_NUM_GESTION = @numero
        """;

    internal const string AdresseV2 = """
        SELECT CONCAT_WS(' ', NULLIF(a.ADRBS_PRE_ADRESSE, ''), NULLIF(a.ADRBS_NUM_VOIE, ''), NULLIF(a.ADRBS_COMPLEMENT_NO, ''), NULLIF(v.R_TYPEVOIE_LIBELLE_ECRAN, ''), NULLIF(a.ADRBS_NOM_VOIE, ''),
                      'BP ' + NULLIF(a.ADRBS_BOITE_POSTALE, ''), NULLIF(a.ADRBS_SUITE_ADRESSE, ''), NULLIF(a.ADRBS_CODE_POSTAL, ''), NULLIF(a.ADRBS_LOCALITE_POSTALE, ''),
                      'CEDEX' + CASE WHEN a.ADRBS_CEDEX = '.' THEN '' ELSE ' ' + NULLIF(a.ADRBS_CEDEX, '') END,
                      CASE WHEN ISNULL(a.ADRBS_PAYS, '') NOT IN ('', 'FRA') THEN (SELECT p.R_PAYS_LIBELLE_ECRAN FROM dbo.PAYS AS p WHERE p.R_PAYS_VALEUR = a.ADRBS_PAYS) END) AS Adresse
        FROM dbo.ADRESSE_BASE AS a LEFT JOIN dbo.TYPE_VOIE AS v ON v.R_TYPEVOIE_VALEUR = a.ADRBS_TYPE_VOIE WHERE a.ADRBS_ID_ADRBS = x.ETBLS_ID_ADRBS
        """;

    private static readonly string[] Champs = ["Siren", "Nom", "Forme", "Adresse", "Immatriculation", "Radiation", "Siege", "Commercial", "Debut", "Capital", "Naf"];

    /// <summary>Les blancs doubles de la saisie ne sont pas un écart : l'écran n'en montre qu'un.</summary>
    private static string Serre(string texte) => string.Join(' ', texte.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <param name="numeros">Les dossiers à montrer ; aucun : les témoins.</param>
    public static async Task<int> ComparerCopieAsync(string[] numeros)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        string Connexion(string nomBase) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString;
        await using var copie = await OuvrirAsync(Connexion(d.Copie));
        await using var v3 = await OuvrirAsync(Connexion(d.BaseV3));

        async Task<Dictionary<string, string>?> EnV2(string numero)
        {
            await using var cmd = new SqlCommand(RequeteV2.Replace("/*adresse*/", AdresseV2, StringComparison.Ordinal), copie) { CommandTimeout = 60 };
            cmd.Parameters.AddWithValue("@numero", numero);
            await using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? Champs.ToDictionary(c => c, c => Serre(Convert.ToString(r[c], CultureInfo.InvariantCulture)!)) : null;
        }
        // Ce que la page montre : le bandeau, et l'extrait par ses lignes -- pas seulement ce que le serveur a rendu.
        async Task<Dictionary<string, string>?> EnV3(string numero)
        {
            if (await LectureDossier.LireAsync(v3, d.Greffe, numero, CancellationToken.None) is not { } x) return null;
            var lignes = ApercuKbisDossier.Vue(x, d.Greffe).Sections.SelectMany(s => s.Lignes).ToDictionary(l => l.Titre, l => l.Libelle);
            string Ligne(string titre) => lignes.GetValueOrDefault(titre, "");
            var capital = Ligne("Capital social").Split(" (")[0];
            capital = capital.Contains(' ') ? capital[..capital.LastIndexOf(' ')] : capital;   // sans la monnaie
            var lus = new Dictionary<string, string>
            {
                ["Siren"] = x.Siren, ["Nom"] = x.Designation, ["Forme"] = x.Identite.FormeJuridique, ["Adresse"] = x.Identite.Adresse, ["Immatriculation"] = Ligne("Date d'immatriculation"),
                ["Radiation"] = Ligne("Immatriculation radiée le"), ["Siege"] = Ligne("Adresse du siège"), ["Commercial"] = Ligne("Nom commercial"), ["Debut"] = Ligne("Date de commencement d'activité"),
                ["Capital"] = decimal.TryParse(capital, NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var m) ? m.ToString("0.00", CultureInfo.InvariantCulture) : capital, ["Naf"] = Ligne("Code NAF"),
            };
            return lus.ToDictionary(p => p.Key, p => Serre(p.Value));
        }

        var ecarts = 0;
        Console.WriteLine($"Greffe {d.Greffe}. RIG v2 : {d.Copie}. La page : {d.BaseV3}.\n\n| Dossier | Champ | SELECT RIG v2 sur la copie | La page de RIG V3 | |\n|---|---|---|---|---|");
        foreach (var numero in numeros.Length > 0 ? numeros : Temoins)
        {
            var (v2, lu) = (await EnV2(numero), await EnV3(numero));
            if (v2 is null || lu is null) { ecarts++; Console.WriteLine($"| {numero} | | {(v2 is null ? "absent" : "présent")} | {(lu is null ? "absent" : "présent")} | ÉCART |"); continue; }
            foreach (var c in Champs)
            {
                if (v2[c] != lu[c]) ecarts++;
                if (v2[c].Length + lu[c].Length > 0) Console.WriteLine($"| {numero} | {c} | {v2[c]} | {lu[c]} | {(v2[c] == lu[c] ? "égal" : "ÉCART")} |");
            }
        }

        // D'autres dossiers : ceux qui ont un établissement dans la copie d'abord, puis un échantillon des autres.
        var autres = new List<string>();
        await using (var cmd = new SqlCommand("""
            SELECT TOP (400) s.DSSRC_NUM_GESTION FROM dbo.DOSSIER_RCS AS s
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM dbo.ETABLISSEMENT AS x WHERE x.ETBLS_ID_DSRCS = s.DSSRC_ID_DSRCS) THEN 0 ELSE 1 END, s.DSSRC_ID_DSRCS % 101, s.DSSRC_ID_DSRCS
            """, copie))
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) autres.Add(r.GetString(0));
        var fautifs = new List<string>();
        foreach (var numero in autres)
        {
            var (v2, lu) = (await EnV2(numero), await EnV3(numero));
            if (v2 is null || lu is null) fautifs.Add($"{numero} : absent d'un côté");
            else fautifs.AddRange(Champs.Where(c => v2[c] != lu[c]).Select(c => $"{numero} {c} : « {v2[c]} » / « {lu[c]} »"));
        }
        Console.WriteLine($"\n{autres.Count} autres dossiers comparés sur {Champs.Length} champs : {(fautifs.Count == 0 ? "aucun écart." : $"{fautifs.Count} ÉCART(S) : {string.Join(" ; ", fautifs.Take(12))}")}");
        return ecarts + fautifs.Count == 0 ? 0 : 1;
    }
}
