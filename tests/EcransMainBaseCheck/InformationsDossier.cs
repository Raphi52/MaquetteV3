using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

/// <summary>
/// Le banc d'« INFORMATIONS DU DOSSIER » (Serveur/Socle/EcransMain/LectureInformationsDossier.cs, plan-000b8029, lot 4, 17/12/2026).
///
/// <see cref="JouerAsync"/> : une base à lui (Jeux/informations-dossier.sql), où chaque table a une ligne rattachée au dossier par chacun de
/// ses liens, et sa jumelle d'un autre dossier ; puis la route, et la fiche telle que la page la montre.
///
/// <see cref="ComparerCopieAsync"/> : « EcransMainBaseCheck.exe informations-copie [numéro...] », sur les données de développement de ce poste.
/// CHAQUE champ que la fiche montre, en face d'un SELECT écrit à part sur la copie de RIG_DEV, aux tables de RIG v2 : les mêmes lignes, les
/// mêmes valeurs, et le compteur « Renseignés » égal au nombre de valeurs du SELECT. Des champs des dossiers témoins sont montrés ; puis, pour
/// chaque table, des dossiers qui y ont des lignes sont comparés en entier. Sort 1 s'il y a un écart.
///
/// <see cref="EcrireTablesAsync"/> : « EcransMainBaseCheck.exe informations-tables », la première partie du jeu, quand RIG v2 change une table.
/// </summary>
internal sealed partial class BancInformations(Action<bool, string> exiger, string racine, string connexionCommune, ClientServeur client, HttpClient http, JsonSerializerOptions json, string agent)
{
    private const string Greffe = "9225", GreffeAbsent = "9299";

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

    private static JsonElement Valeur(object? v) => JsonSerializer.SerializeToElement(v);

    private static ParametresFiche Parametres(InformationsDossierLues? lues, string numero)
        => new(numero, "Dossier RCS", InformationsDossier.LibelleNoeud, InformationsDossier.Sections, InformationsDossier.ProcessusSources, null, 1, null, true) { Lues = lues };

    /// <summary>Tout ce que la fiche montre, étape après étape : (table, clé de la ligne, colonne) -> valeur ; et sa vue sur « Tous ».</summary>
    private static (Dictionary<(string Table, int Ligne, string Colonne), string> Valeurs, VueFiche Vue) ToutLire(InformationsDossierLues lues)
    {
        var session = FicheInformationsDossier.Ouvrir(Parametres(lues, lues.Numero));
        var valeurs = new Dictionary<(string, int, string), string>();
        var vue = FicheInformationsDossier.Agir(session, "remplissage", Valeur(2));
        for (var i = 0; i < vue.Frise!.Pas.Length; i++)
            foreach (var c in FicheInformationsDossier.Agir(session, "page", Valeur(i)).Sections.SelectMany(s => s.Champs.Concat(s.Lignes.SelectMany(l => l.Champs))))
                if (CleDeChamp().Match(c.Cle) is { Success: true } m) valeurs.Add((m.Groups[1].Value, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value), c.Valeur);
        FicheInformationsDossier.Fermer(session);
        return (valeurs, vue);
    }

    [GeneratedRegex(@"^([A-Z0-9_]+)\[(\d+)\]\.(.+)$")]
    private static partial Regex CleDeChamp();

    public async Task JouerAsync()
    {
        await using var b = await BaseJetable.CreerAsync("EcrMainInfos");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = await OuvrirAsync(b.Connexion);
        var jeu = await File.ReadAllTextAsync(Path.Combine(racine, "tests", "EcransMainBaseCheck", "Jeux", "informations-dossier.sql"));
        await LiensDuJeu.PoserAsync(b.Connexion, () => ExecuterAsync(cn, jeu));
        Task<InformationsDossierLues?> Lire(string numero) => LectureInformationsDossier.LireAsync(cn, numero, CancellationToken.None);
        static string Prix(decimal montant) => montant.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"));

        // ---- Les 523 champs de la fiche ont leur colonne : celle que ColonnesRig nomme, dans les tables de RIG v2.
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT TABLE_NAME + '.' + COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'v2'", cn))
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) colonnes.Add(r.GetString(0));
        // Les tables passees au modele neuf : leur carte dit le nom V3 de chacune de leurs colonnes.
        colonnes.UnionWith(ModeleNeuf.Tables.SelectMany(t => t.NomsV3.Keys.Concat(t.Rendues.Keys).Select(c => $"{t.V2}.{c}")).Concat(ModeleNeuf.DansLaMention.Keys.Select(c => $"{c.Table}.{c.Colonne}")));
        var orphelins = InformationsDossier.Sections.Where(s => s.Table != "DOSSIER_RCS").SelectMany(s => s.Champs.Select(c => ColonnesRig.Resoudre(s.Table, c.Colonne)))
            .Where(c => !c.Resolue || !colonnes.Contains(c.ToString())).ToArray();
        exiger(orphelins.Length == 0 && InformationsDossier.NombreChamps == 523,
            $"informations : chaque champ de la fiche a sa colonne dans RIG v2{(orphelins.Length > 0 ? " ; sans colonne : " + string.Join(", ", orphelins.Take(8)) : "")}");

        var lu = (await Lire("2014 b 00001"))!;
        LigneInformationsLue[] Bloc(string table) => lu.Blocs.Single(x => x.Table == table).Lignes;
        string[] Noms(string table) => [.. Bloc(table).Select(l => l.Nom)];
        exiger(lu is { Id: 1, Numero: "2014B00001" } && lu.Blocs.Select(x => x.Table).Order().SequenceEqual(InformationsDossier.Sections.Select(s => s.Table).Order()) && !lu.Blocs.Any(x => x.Absente),
            $"informations : le dossier par son numéro espacé, et un bloc par section de la fiche ({lu.Blocs.Length})");
        var dossierSansColonne = InformationsDossier.Sections[0].Champs.Where(c => !Bloc("DOSSIER_RCS")[0].Valeurs.ContainsKey(c.Colonne)).Select(c => c.Colonne).ToArray();
        exiger(dossierSansColonne.Length == 0, $"informations : les 24 champs du dossier ont la leur dans la V3{(dossierSansColonne.Length > 0 ? " ; sans colonne : " + string.Join(", ", dossierSansColonne) : "")}");
        exiger(!lu.Blocs.SelectMany(x => x.Lignes).Any(l => l.Valeurs.Values.Append(l.Nom).Any(v => v.Contains("ECARTE", StringComparison.OrdinalIgnoreCase) || v == Prix(4))),
            "informations : aucune ligne d'un autre dossier");

        // ---- Plusieurs lignes : toutes, nommées, les vivantes d'abord.
        exiger(Noms("DIRIGEANT").SequenceEqual(["Président — ROSNOBLET Stéphane", "Administrateur — ROSNOBLET Stéphane", "Administrateur — SODEVIM", "Administrateur — PUENTE Cesar (jusqu'au 04/01/2015)",
                                                "Commissaire aux comptes titulaire — AUDIT ET CIE (supprimé)"]),
            $"cinq dirigeants : cinq lignes nommées, les deux mandats du même homme, les supprimés à la fin et dits ({string.Join(" | ", Noms("DIRIGEANT"))})");
        exiger(Noms("DIRIGEANT_PP").SequenceEqual(["ROSNOBLET Stéphane — Président", "ROSNOBLET Stéphane — administrateur", "PUENTE Cesar — administrateur (jusqu'au 04/01/2015)"])
               && Noms("DIRIGEANT_PM").SequenceEqual(["SODEVIM — administrateur", "AUDIT ET CIE — commissaire aux comptes titulaire (supprimé)"])
               && Noms("REPRESENTANT_PM").SequenceEqual(["MARTIN Anne — représente SODEVIM"]),
            $"leur identité suit l'ordre de leur mandat ({string.Join(" | ", Noms("DIRIGEANT_PP").Concat(Noms("DIRIGEANT_PM")).Concat(Noms("REPRESENTANT_PM")))})");
        exiger(Noms("ETABLISSEMENT").SequenceEqual(["Siège de la PM — 10 Rue du Stade 38000 GRENOBLE", "Etbls principal de la PM — LE STADE", "Ancien siège de la PM — 3 Rue Moyrand 38100 GRENOBLE (jusqu'au 07/03/2016)",
                                                    "Etbls principal de la PM — 3 Rue Moyrand 38100 GRENOBLE (supprimé)"]),
            $"quatre établissements : le siège, le principal, puis les deux supprimés ({string.Join(" | ", Noms("ETABLISSEMENT"))})");
        // Le texte d'office d'une mention est dans la mention, comme les autres (rcs.Mention.Texte) : la fiche le montre avec les observations.
        exiger(Noms("MENTION_OBSERVATION").SequenceEqual(["Mention F14/011542 du 12/08/2014 — ZZZ", "Mention F15/006134 du 31/03/2015 — Changement de dirigeant", "Mention J16/1 du 01/01/2016", "Mention"])
               && Noms("OBSERVATION_RCS").SequenceEqual(["Mention F14/011542 du 12/08/2014", "Mention F15/006134 du 31/03/2015", "Mention J16/1 du 01/01/2016", "Mention"])
               && Bloc("OBSERVATION_RCS")[3].Valeurs["TEXTE_MENTION"] == "Autre mention d'office" && Bloc("OFFICE_PC").Length + Bloc("OFFICE_AUTRE").Length == 0 && Bloc("MENTION_SPECIAL").Single() is { Nom: "Mention J16/1 du 01/01/2016" } ms && ms.Valeurs["DUREE_INTERDICTION"] == "18",
            $"mentions : dans leur ordre, un code sans libellé reste tel quel, chaque texte porte le nom de sa mention ({string.Join(" | ", Noms("MENTION_OBSERVATION"))})");
        exiger(Noms("EXERCICE").SequenceEqual(["Exercice clos le 30/06/2016", "Exercice clos le 30/06/2015"]), "exercices : le plus récent d'abord");
        exiger(Noms("ACTIVITE").SequenceEqual(["Activité de l'inscrit", "Etbls principal de la PM — LE STADE"])
               && Bloc("ACTIVITE").Select(a => a.Valeurs["ACTIVITE_DECLAREE"]).SequenceEqual(["Club de football", "Organisation de rencontres"])
               && Bloc("BRANCHE_ACTIVITE").Single() is { Nom: "Accessoire — etbls principal de la PM — LE STADE" } branche && branche.Valeurs["PARTIE_ACTIVITE"] == "Buvette",
            "activités : celle du dossier, celle d'un établissement, celle d'une branche");
        exiger(Bloc("LOI_1956").Length == 2 && Bloc("ACTIVITE_CONDITIONS_EXERCICE").Length == 2 && Bloc("MUTATION_FONDS").Single() is { Nom: "Sous seing privé — etbls principal de la PM — LE STADE" } mutation
               && mutation.Valeurs["MONTANT"] == Prix(1234.5m),
            $"loi de 1956 et conditions : par l'établissement et par sa branche ; une mutation au prix de -1 n'en est pas une ({string.Join(" | ", Noms("MUTATION_FONDS"))})");
        exiger(Noms("ENTOURAGE").SequenceEqual(["Précédent exploitant — ANCIEN CLUB", "Précédent exploitant — DURAND Zoé", "Précédent exploitant — VENDEUR SA"]),
            "entourage : celui de la société, d'un établissement, d'une mutation");

        // ---- Les valeurs : libellés, dates, oui/non, montants, adresses, pourcentages, numéros.
        var (dossier, morale, premier) = (Bloc("DOSSIER_RCS").Single().Valeurs, Bloc("INSCRIT_PM").Single().Valeurs, Bloc("DIRIGEANT")[0].Valeurs);
        exiger((dossier["SIREN"], dossier["DATE_IMMAT"], dossier["TYPE_RCS"], dossier["ETAT_DOSSIER"], dossier["EIRL"], dossier["DATE_RADIATION"], dossier["MOTIF_IMMAT"])
               == ("804 054 021", "12/08/2014", "Société commerciale, principale", "Actif", "Non", "", "Z") && Bloc("DOSSIER_RCS").Single().Nom == "",
            "valeurs du dossier : jj/mm/aaaa, oui/non en clair, les codes par leur libellé, vide quand la base n'a rien, le code sans sa table");
        exiger((morale["FORME_JURIDIQUE_UTI"], morale["DUREE"], morale["CLOTURE_STATUTAIRE"], Bloc("CAPITAL").Single().Valeurs["MONTANT"], Bloc("CAPITAL").Single().Valeurs["MONNAIE"])
               == ("Sté par actions simplifiée", "99", "30/06", Prix(570000), "EUROS"), "valeurs de la société : forme, durée, clôture en jour et mois, capital comme sur l'extrait");
        exiger((premier["ID_ADRBS"], premier["PERSONNE_PHYSIQUE"], premier["DATE_ENTREE"]) == ("10 Rue du Stade 38000 GRENOBLE", "Oui", "21/12/2015") && !premier.ContainsKey("ID_DSRCS")
               && Bloc("ACTIVITE")[0].Valeurs["CODE_NAF"] == "9312Z — Activités de clubs de sports" && Bloc("HORS_RESSORT").Single() is { Nom: "6901 — GTC Lyon — 2018B04521" },
            "une adresse en toutes lettres, jamais une clé ; un code NAF ou de greffe garde son numéro");
        var modalites = Bloc("BEN_EFFEC_MODAL_CTRL").Single();
        exiger((modalites.Nom, modalites.Valeurs["CAPITAL_PCT_TOTAL"], modalites.Valeurs.GetValueOrDefault("CAP_DIRECT_PLEIN")) == ("ROSNOBLET Stéphane", "33,3333", "50"),
            "bénéficiaire : ses pourcentages, même ceux dont RIG v2 écrit la colonne en minuscules (BENMC_CAP_DIRECT_plein)");

        // ---- Une personne physique, un dossier vide, un numéro inconnu.
        var lina = (await Lire("2026A00002"))!;
        string[] DeLina(string table) => [.. lina.Blocs.Single(x => x.Table == table).Lignes.Select(l => l.Nom)];
        exiger(DeLina("INSCRIT_PP").SequenceEqual([""]) && DeLina("SITUATION_MATRIMO").SequenceEqual(["BENALI Lina Sarah"]) && DeLina("TNS").SequenceEqual(["BENALI Lina Sarah"])
               && DeLina("TNS_BENEFICIAIRE").SequenceEqual(["HADDAD Yanis — ayant droit de BENALI Lina Sarah"]) && DeLina("INSAISISSABILITE").Length == 1 && DeLina("AFFECTATION_PATRIMOINE").SequenceEqual(["LINA LIVRE EIRL (supprimé)"])
               && lina.Blocs.Single(x => x.Table == "INSCRIT_PP").Lignes[0].Valeurs["PAYS"] == "Algérie" && lina.Blocs.Single(x => x.Table == "AFFECTATION_PATRIMOINE").Lignes[0].Valeurs["DATE_CLOTURE"] == "31/12"
               && DeLina("INSCRIT_PM").Length + DeLina("DIRIGEANT").Length == 0,
            "personne physique : son conjoint, son régime et son ayant droit, son patrimoine affecté ; ni société ni dirigeant");
        exiger(Noms("TNS").SequenceEqual(["ROSNOBLET Stéphane"]) && Noms("SITUATION_MATRIMO").SequenceEqual(["ROSNOBLET Stéphane"]), "société : le régime et la situation matrimoniale d'un dirigeant sont à lui");
        var vide = (await Lire("2014B00003"))!;
        exiger(vide.Blocs.Where(x => x.Lignes.Length > 0).Select(x => x.Table).SequenceEqual(["DOSSIER_RCS"]), "un dossier sans rien d'autre : trente blocs vides, rien d'inventé");
        exiger(await Lire("2026B09999") is null, "un numéro que la base n'a pas : aucune information");

        // Même structure que la table de Program.cs pour les verrous et les tâches de l'accueil.
        await ExecuterAsync(cn, """
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_DSRCS int, DMND_ID_UTLST int,
                DMND_NUM_DEMANDE varchar(11), DMND_NOM varchar(255), DMND_NUM_INDICATIF varchar(14), DMND_ETAT_DEMANDE varchar(1),
                DMND_EN_COURS bit, DMND_CODE_PROSS varchar(40), DMND_DATE_CREATION datetime, DMND_DATE_MODIFICATION datetime);
            """);

        // ---- La route, au nom d'un agent admis.
        var serveur = new SqlConnectionStringBuilder(b.Connexion);
        await using (var commune = await OuvrirAsync(connexionCommune))
            await ExecuterAsync(commune, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@g, 'INFORMATIONS', @s, 'AUCUNE_INFOS', @b, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@g", Greffe), ("@s", serveur.DataSource), ("@b", serveur.InitialCatalog));
        await ExecuterAsync(cn, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'INFOS', N'Informations');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC', 'Banc des informations');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 1, @a, 'BANC', 'Informations', 'BANCINFO', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT 2, 'banc.chef', 'BANC', 'Validation', 'VALINFO', 'M.', @g, Id, 0 FROM soc.Service
            UNION ALL SELECT 3, 'banc.tiers', 'BANC', 'Tiers', 'TIERS', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES
                ('VDOSSIER','Dossier','DLL'), ('XBCORRI','Correction PM','DLL'), ('XACORRI','Correction PP','DLL');
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'VDOSSIER','ancien' FROM soc.Compte WHERE IdV2 IN (1,2);
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(Greffe, "2014 B 00001"), json))!.Informations!;
        exiger(JsonSerializer.Serialize(parRoute, json) == JsonSerializer.Serialize(lu, json), "route des informations : ce que lit la lecture");
        exiger((await http.GetFromJsonAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(Greffe, "2026B09999"), json))!.Informations is null, "route : un numéro inconnu n'est pas une panne, la réponse le dit");
        exiger((await http.GetAsync(RoutesInformationsDossier.Pour(GreffeAbsent, "2014B00001"))).StatusCode == HttpStatusCode.NotFound, "route : greffe absent -> 404, sans repli");
        exiger(await LectureEcransMain.LireAsync(client, Greffe, "ces informations", (s, g) => s.LireAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(g, "2026A00002"))) is { DuServeur: true, Valeur.Informations.Id: 2 },
            "pont : la même lecture par le client de l'application");

        await CircuitAsync(cn);

        // ---- Une base à qui il manque une table et une colonne : la fiche le dit, au lieu de champs vides « à saisir ».
        string[] absents = [];
        foreach (var manque in new[] { "ALTER TABLE v2.TNS DROP COLUMN TNS_MSA;", "DROP TABLE v2.TNS;" })
        {
            await ExecuterAsync(cn, manque);
            absents = [.. absents, .. ToutLire((await Lire("2014B00001"))!).Vue.Absents];
        }
        exiger(absents.SequenceEqual(["Travailleur non salarié : Msa", "Travailleur non salarié"]), $"une colonne, puis une table, que la base n'a pas se nomment ({string.Join(", ", absents)})");
    }

    private async Task CircuitAsync(SqlConnection cn)
    {
        const string numero = "2014B00001", chef = "banc.chef", tiers = "banc.tiers";
        var route = RoutesInformationsDossier.Pour(Greffe, numero);
        Task<InformationsDossierDemande> Relire() => client.LireAsync<InformationsDossierDemande>(route);
        Task<InformationsDossierDemande> Envoyer(GesteDossier geste) => client.EnvoyerAsync<GesteDossier, InformationsDossierDemande>(route, geste);

        async Task<HttpResponseMessage> Appel(string acteur, string chemin, GesteDossier? geste = null)
        {
            using var requete = new HttpRequestMessage(geste is null ? HttpMethod.Get : HttpMethod.Post, chemin);
            requete.Headers.Add(RoutesIdentite.EnTeteCompte, acteur);
            if (geste is not null) requete.Content = JsonContent.Create(geste, options: json);
            return await http.SendAsync(requete);
        }
        async Task<T> LirePour<T>(string acteur, string chemin, GesteDossier? geste = null) where T : class
        {
            using var r = await Appel(acteur, chemin, geste);
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<T>(json))!;
        }
        async Task Refus(string acteur, GesteDossier? geste, int code, string cas)
        {
            using var r = await Appel(acteur, route, geste);
            exiger((int)r.StatusCode == code, $"refus {cas} : HTTP {(int)r.StatusCode} attendu {code}");
        }
        async Task<int> Attentes()
        {
            await using var q = new SqlCommand("SELECT COUNT(*) FROM soc.ModificationDossier WHERE Accord IS NULL", cn);
            return (int)(await q.ExecuteScalarAsync())!;
        }
        static string Champ(InformationsDossierDemande lu, string table, int ligne, string nom)
            => lu.Informations!.Blocs.Single(b => b.Table == table).Lignes.Single(l => l.Id == ligne).Valeurs[nom];
        static bool Intact(InformationsDossierDemande lu) => Champ(lu, "DIRIGEANT", 101, "DATE_ENTREE") == "21/12/2015"
            && Champ(lu, "DOSSIER_RCS", 1, "PROVISOIREMENT_SANS") == "Non";
        var sans = await Relire();
        var changement = new CorrectionDossier("DIRIGEANT[101].DATE_ENTREE", "21/12/2015", "23/12/2015");
        var proposition = new GesteDossier(1, sans.Circuit!.Version, [changement]);
        exiger(sans.Circuit.Modifiables.Length == 0 && sans.Circuit.Message.Contains("Aucun autre responsable"), "aucun responsable : fiche protégée");
        await Refus(agent, proposition, 422, "sans destinataire");
        await Refus(tiers, null, 403, "lecture sans droit");
        await Refus(tiers, proposition, 403, "envoi sans droit");
        using (var absent = await Appel(tiers, RoutesInformationsDossier.Pour(Greffe, "2026B09999")))
            exiger(absent.StatusCode == HttpStatusCode.Forbidden, "sans droit : même refus pour un numéro absent");
        await Refus(tiers, proposition with { Dossier = 99999 }, 403, "identifiant absent sans droit");
        await ExecuterAsync(cn, """
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'XBCORRI','ancien' FROM soc.Compte WHERE IdV2=2;
            INSERT INTO v2.DEMANDE (DMND_ID_DMND,DMND_ID_DSRCS,DMND_EN_COURS,DMND_ETAT_DEMANDE) VALUES (10,1,0,'W');
            """);
        await Refus(agent, proposition, 409, "verrou KBIS");
        await ExecuterAsync(cn, "UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE='V' WHERE DMND_ID_DMND=10");
        await Refus(agent, proposition with { Corrections = [] }, 422, "envoi vide");
        await Refus(agent, proposition with { Corrections = [changement, changement] }, 422, "doublon");
        await Refus(agent, proposition with { Corrections = [changement with { Cle = "DIRIGEANT[109].DATE_ENTREE" }] }, 422, "ligne d’un autre dossier");
        await Refus(agent, proposition with { Corrections = [changement with { Cle = "DIRIGEANT[103].DATE_ENTREE" }] }, 422, "mandat terminé");
        await Refus(agent, proposition with { Corrections = [changement with { Cle = "DOSSIER_RCS[1].NUM_GESTION" }] }, 422, "champ système");
        await Refus(agent, proposition with { Corrections = [changement with { Avant = "01/01/2000" }] }, 409, "origine falsifiée");
        await Refus(agent, proposition with { Corrections = [new("DOSSIER_RCS[1].DATE_IMMAT", "12/08/2014", "")] }, 422, "champ requis effacé");
        await Refus(agent, proposition with { Corrections = [new("DOSSIER_RCS[1].PROVISOIREMENT_SANS", "Non", "1")] }, 422, "booléen invalide");
        await Refus(agent, proposition with { Corrections = [new("INSCRIT_PM[11].DUREE", "99", "099")] }, 422, "valeur inchangée malgré un autre format");
        await Refus(agent, proposition with { Version = "ancienne" }, 409, "version dépassée au dépôt");
        exiger(await Attentes() == 0 && Intact(await Relire()), "les refus n’ont créé aucune demande ni écriture de la fiche");

        var initial = await Relire();
        var sansCircuit = FicheInformationsDossier.Ouvrir(Parametres(initial.Informations, numero));
        foreach (var geste in new[] { "demanderModification", "envoyerDemande", "validerDemande", "refuserDemande" })
        {
            var bloque = false;
            try { await FicheInformationsDossier.AgirAsync(sansCircuit, geste, Valeur(null)); }
            catch (InvalidOperationException) { bloque = true; }
            exiger(bloque && FicheInformationsDossier.Vue(sansCircuit) is { LectureSeule: true, Verrou.EnAttente: false }, $"sans circuit : {geste} refusé");
        }
        FicheInformationsDossier.Fermer(sansCircuit);
        await LaFicheAsync(initial.Informations!, Parametres(initial.Informations, numero) with { Circuit = initial.Circuit, Transmettre = Envoyer });
        var taches = RoutesEcransMain.Pour(RoutesTaches.Taches, Greffe);
        async Task<bool> DansLaFile(string acteur) => (await LirePour<TachesLues>(acteur, taches)).Lignes.Any(t => t.Dossier == numero && t.Traitement == "XBCORRI");
        exiger(await Attentes() == 1 && await DansLaFile(chef) && !await DansLaFile(agent) && Intact(await Relire()),
            "réouverture : une seule tâche du responsable, KBIS inchangé");
        var recu = await LirePour<InformationsDossierDemande>(chef, route);
        var demande = recu.Circuit!.Attente!;
        exiger(demande is { PeutDecider: true, Destinataire: chef, Corrections.Length: 2 } && demande.Auteur == agent
            && demande.Corrections.Contains(changement) && Intact(recu), "le responsable retrouve auteur, dossier, modifications et ligne après fermeture");
        var accord = new GesteDossier(1, recu.Circuit.Version, [], demande.Id, true);
        await Refus(agent, accord, 403, "auto-validation");
        await ExecuterAsync(cn, """
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'VDOSSIER','ancien' FROM soc.Compte WHERE IdV2=3
            UNION ALL SELECT Id,'XBCORRI','ancien' FROM soc.Compte WHERE IdV2=3;
            """);
        await Refus(tiers, accord, 403, "autre responsable non destinataire");
        exiger(!await DansLaFile(tiers) && (await LirePour<InformationsDossierDemande>(tiers, route)).Circuit!.Attente is null,
            "les autres responsables ne reçoivent ni la tâche ni le détail de la demande");
        await ExecuterAsync(cn, "DELETE FROM soc.CompteFonction WHERE IdCompte=(SELECT Id FROM soc.Compte WHERE IdV2=3)");
        await Refus(agent, proposition, 409, "deuxième dépôt concurrent");
        await Refus(chef, accord with { Corrections = [changement] }, 422, "substitution des valeurs à la décision");
        await ExecuterAsync(cn, "UPDATE v2.DEMANDE SET DMND_EN_COURS=1 WHERE DMND_ID_DMND=10");
        await Refus(chef, accord, 409, "verrou KBIS apparu après dépôt");
        await ExecuterAsync(cn, "UPDATE v2.DEMANDE SET DMND_EN_COURS=0 WHERE DMND_ID_DMND=10");
        await ExecuterAsync(cn, "UPDATE soc.CompteFonction SET Fonction='XACORRI' WHERE Fonction='XBCORRI'");
        await Refus(chef, accord, 403, "habilitation retirée pour ce type de dossier");
        exiger(!await DansLaFile(chef) && Intact(await Relire()), "droit retiré : tâche masquée et dossier intact");
        await ExecuterAsync(cn, "UPDATE soc.CompteFonction SET Fonction='XBCORRI' WHERE Fonction='XACORRI'");
        await ExecuterAsync(cn, "UPDATE soc.Compte SET Desactive=1 WHERE IdV2=2");
        await Refus(chef, accord, 403, "responsable désactivé");
        await ExecuterAsync(cn, "UPDATE soc.Compte SET Desactive=0 WHERE IdV2=2");
        var session = FicheInformationsDossier.Ouvrir(Parametres(recu.Informations, numero) with {
            Circuit = recu.Circuit, Transmettre = g => LirePour<InformationsDossierDemande>(chef, route, g) });
        var decision = await FicheInformationsDossier.AgirAsync(session, "validerDemande", Valeur(null));
        FicheInformationsDossier.Fermer(session);
        var apres = await Relire();
        exiger(decision.Verrou is { EnAttente: false } && !await DansLaFile(chef) && await Attentes() == 0 && apres.Circuit!.Message.Contains("validée")
            && Champ(apres, "DIRIGEANT", 101, "DATE_ENTREE") == "23/12/2015" && Champ(apres, "DIRIGEANT", 100, "DATE_ENTREE") == "21/12/2015"
            && Champ(apres, "DOSSIER_RCS", 1, "PROVISOIREMENT_SANS") == "Oui", "validation : deux valeurs relues en V3, autre mandat intact, tâche retirée");
        await Refus(chef, accord, 409, "rejeu de décision");

        var retour = proposition with { Version = apres.Circuit!.Version,
            Corrections = [changement with { Avant = "23/12/2015", Apres = "24/12/2015" }] };
        var attente = (await Envoyer(retour)).Circuit!.Attente!;
        var decider = accord with { Demande = attente.Id, Version = retour.Version };
        await ExecuterAsync(cn, "UPDATE rcs.DirigeantNomme SET DateEntree='20151225' WHERE Id=101");
        await Refus(chef, decider, 409, "modification concurrente après dépôt");
        exiger(await Attentes() == 1 && Champ(await Relire(), "DIRIGEANT", 101, "DATE_ENTREE") == "25/12/2015", "conflit : valeur concurrente préservée, demande encore en attente");
        await LirePour<InformationsDossierDemande>(chef, route, decider with { Accord = false });
        var refuse = await Relire();
        exiger(await Attentes() == 0 && refuse.Circuit!.Message.Contains("refusée") && Champ(refuse, "DIRIGEANT", 101, "DATE_ENTREE") == "25/12/2015",
            "refus du responsable relu sans appliquer la proposition");

        // Une écriture acceptée par SQL ne prouve pas que le dossier a retenu la décision.
        // La base de ce seul essai rétablit la date après l'UPDATE, sans renvoyer d'erreur.
        var ultime = await Envoyer(new(1, refuse.Circuit!.Version, [
            new("DOSSIER_RCS[1].PROVISOIREMENT_SANS", "Oui", "Non"),
            changement with { Avant = "25/12/2015", Apres = "26/12/2015" }]));
        var dernier = accord with { Demande = ultime.Circuit!.Attente!.Id, Version = ultime.Circuit.Version };
        await ExecuterAsync(cn, """
            CREATE TRIGGER rcs.RetablirDate ON rcs.Dirigeant AFTER UPDATE AS
            BEGIN
                SET NOCOUNT ON;
                UPDATE d SET DateEntree = a.DateEntree
                FROM rcs.Dirigeant d JOIN deleted a ON a.Id = d.Id;
            END
            """);
        await Refus(chef, dernier, 409, "relecture différente de la décision");
        var intact = await Relire();
        exiger(await Attentes() == 1 && await DansLaFile(chef) && Champ(intact, "DIRIGEANT", 101, "DATE_ENTREE") == "25/12/2015"
            && Champ(intact, "DOSSIER_RCS", 1, "PROVISOIREMENT_SANS") == "Oui",
            "relecture non conforme : décision et toutes les écritures annulées, tâche conservée");

        // Le titulaire perd définitivement XBCORRI. Même avec ce droit, l'auteur ne peut pas se remplacer lui-même.
        const string externe = "banc.externe", autre = "banc.autre";
        await ExecuterAsync(cn, """
            DELETE FROM soc.CompteFonction WHERE IdCompte=(SELECT Id FROM soc.Compte WHERE IdV2=2) AND Fonction='XBCORRI';
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('9298','AUTRE','Autre greffe');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService)
            SELECT 4, 'banc.externe', 'BANC', 'Externe', 'EXT', 'M.', CodeGreffe, Id FROM soc.Service WHERE Abrege='AUTRE'
            UNION ALL SELECT 5, 'banc.autre', 'BANC', 'Autre', 'ALT', 'M.', CodeGreffe, Id FROM soc.Service WHERE Abrege='INFOS';
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE IdV2 IN (4,5);
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'VDOSSIER','ancien' FROM soc.Compte WHERE IdV2 IN (3,4,5)
            UNION ALL SELECT Id,'XBCORRI','ancien' FROM soc.Compte WHERE IdV2 IN (1,4);
            """);
        await Refus(chef, dernier, 403, "ancien destinataire");
        await Refus(agent, dernier, 403, "auteur désormais habilité");
        await Refus(externe, dernier, 403, "responsable d’un autre greffe");
        await Refus(externe, null, 403, "fiche hors greffe");
        // Le code 9999 n'est pas « un autre greffe » : c'est celui d'un compte créé par Amitel (ServiceComptes.CodeGreffeAmitel), et celui
        // de TOUS les services de la copie de RIG_DEV (conv-3046 : ADMINSINTES et les 102 comptes du 3801 y lisaient « Accès au dossier refusé »).
        const string amitel = "banc.amitel", serviceAmitel = "banc.service9999";
        await ExecuterAsync(cn, """
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('9999','AMITEL','Amitel');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService)
            SELECT 6, 'banc.amitel', 'BANC', 'Amitel', 'AMI', 'M.', '9999', Id FROM soc.Service WHERE Abrege='AMITEL'
            UNION ALL SELECT 7, 'banc.service9999', 'BANC', 'Greffe', 'G9999', 'M.', @g, Id FROM soc.Service WHERE Abrege='AMITEL';
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE IdV2 IN (6,7);
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine) SELECT Id,'VDOSSIER','ancien' FROM soc.Compte WHERE IdV2 IN (6,7);
            """, ("@g", Greffe));
        foreach (var admis in new[] { amitel, serviceAmitel })
        {
            using var lu = await Appel(admis, route);
            exiger(lu.IsSuccessStatusCode && (await lu.Content.ReadFromJsonAsync<InformationsDossierDemande>(json))?.Informations?.Id == 1,
                $"{admis} (code 9999) lit la fiche du greffe : HTTP {(int)lu.StatusCode}");
        }
        await Refus(externe, null, 403, "autre greffe, toujours refusé à côté du code 9999");
        await Refus(agent, proposition, 409, "second dépôt pendant la vacance");
        var vacance = (await Relire()).Circuit!;
        exiger(vacance.Attente is { PeutDecider: false } && vacance.Attente.Id == dernier.Demande
            && vacance.Message.Length > 0 && await Attentes() == 1 && !await DansLaFile(chef) && !await DansLaFile(agent)
            && !await DansLaFile(externe) && !await DansLaFile(tiers) && !await DansLaFile(autre),
            "sans remplaçant : auteur informé, une demande conservée, aucune tâche indue");

        await ExecuterAsync(cn, """
            INSERT INTO soc.CompteFonction (IdCompte,Fonction,Origine)
            SELECT Id,'XBCORRI','ancien' FROM soc.Compte WHERE IdV2 IN (3,5);
            """);
        var reprise = await LirePour<InformationsDossierDemande>(tiers, route);
        var file = (await LirePour<TachesLues>(tiers, taches)).Lignes.Count(t => t.Dossier == numero && t.Traitement == "XBCORRI");
        exiger(file == 1 && reprise.Circuit!.Attente is { PeutDecider: true, Destinataire: tiers } relue
            && relue.Id == dernier.Demande && relue.Auteur == agent && relue.Corrections.SequenceEqual(ultime.Circuit.Attente.Corrections)
            && (await Relire()).Circuit!.Attente?.Destinataire == tiers,
            $"reprise de la même demande après vacance : tâches={file}, décision={reprise.Circuit!.Attente?.PeutDecider == true}");
        foreach (var exclu in new[] { chef, autre })
        {
            await Refus(exclu, dernier, 403, $"reprise interdite pour {exclu}");
            exiger(!await DansLaFile(exclu) && (await LirePour<InformationsDossierDemande>(exclu, route)).Circuit!.Attente is null,
                $"ni tâche ni détail pour {exclu}");
        }
        await Refus(agent, dernier, 403, "auteur après reprise");
        await Refus(externe, dernier, 403, "autre greffe après reprise");
        await Refus(tiers, dernier, 409, "même contrôle de relecture pour le remplaçant");
        var avantAccord = await Relire();
        exiger(await Attentes() == 1 && await DansLaFile(tiers) && Champ(avantAccord, "DIRIGEANT", 101, "DATE_ENTREE") == "25/12/2015"
            && Champ(avantAccord, "DOSSIER_RCS", 1, "PROVISOIREMENT_SANS") == "Oui",
            "reprise : KBIS intact et tâche conservée après annulation");
        await ExecuterAsync(cn, "DROP TRIGGER rcs.RetablirDate");
        var reponses = await Task.WhenAll(Appel(tiers, route, dernier), Appel(tiers, route, dernier));
        using var un = reponses[0];
        using var deux = reponses[1];
        var codes = reponses.Select(r => (int)r.StatusCode).Order().ToArray();
        exiger(codes.SequenceEqual([200, 409]), $"deux validations concurrentes : HTTP {string.Join("/", codes)}");
        var valide = await Relire();
        exiger(await Attentes() == 0 && !await DansLaFile(tiers) && !await DansLaFile(chef) && !await DansLaFile(autre)
            && valide.Circuit!.Message.Contains("validée par " + tiers) && Champ(valide, "DIRIGEANT", 101, "DATE_ENTREE") == "26/12/2015"
            && Champ(valide, "DOSSIER_RCS", 1, "PROVISOIREMENT_SANS") == "Non",
            "réouverture : décision du remplaçant, KBIS validé, aucune tâche restante");
        await using (var trace = new SqlCommand("""
            SELECT COUNT(*) FROM soc.Journal j JOIN soc.ModificationDossier m ON m.Id=@id
            JOIN soc.Compte d ON d.Id=m.Destinataire JOIN soc.Compte a ON a.Id=m.Auteur
            WHERE j.Ecran='PROC_VDOSSIER' AND j.Verbe='a valide' AND j.IdAgent=m.Destinataire
              AND JSON_VALUE(j.Apres,'$.demande')=@id AND JSON_VALUE(j.Avant,'$.destinataire')=(SELECT Id FROM soc.Compte WHERE IdV2=2)
              AND m.Accord=1 AND m.DecideeLe IS NOT NULL AND d.IdV2=3 AND a.IdV2=1
            """, cn))
        {
            trace.Parameters.AddWithValue("@id", dernier.Demande);
            exiger((int)(await trace.ExecuteScalarAsync())! == 1, "une seule décision tracée, auteur, ancien et nouveau destinataires identifiables");
        }
        if (!codes.Contains(200)) return; // Sans validation la même demande reste ouverte, le dépôt suivant est impossible.

        var nouvelle = await Envoyer(new(1, valide.Circuit!.Version, [changement with { Avant = "26/12/2015", Apres = "27/12/2015" }]));
        var non = new GesteDossier(1, nouvelle.Circuit!.Version, [], nouvelle.Circuit.Attente!.Id, false);
        await ExecuterAsync(cn, """
            UPDATE soc.Compte SET Desactive=1 WHERE IdV2=3;
            UPDATE rcs.DirigeantNomme SET DateEntree='20151228' WHERE Id=101;
            """);
        await Refus(tiers, non, 403, "ancien responsable désactivé");
        await Refus(autre, non with { Accord = true }, 409, "conflit à la reprise");
        exiger(await DansLaFile(autre) && await Attentes() == 1, "conflit : tâche chez le remplaçant seul");
        await LirePour<InformationsDossierDemande>(autre, route, non);
        var fin = await Relire();
        exiger(fin.Circuit!.Message.Contains("refusée par " + autre) && fin.Circuit.Modifiables.Length > 0
            && Champ(fin, "DIRIGEANT", 101, "DATE_ENTREE") == "28/12/2015" && await Attentes() == 0 && !await DansLaFile(autre),
            "refus après remplacement : correction concurrente préservée, dossier rouvert sans tâche");
    }

    /// <summary>La fiche de ces informations, geste par geste, comme la page la pilote (Pont/FicheInformationsDossier.cs).</summary>
    private async Task LaFicheAsync(InformationsDossierLues lues, ParametresFiche parametres)
    {
        var sections = InformationsDossier.Sections;
        var session = FicheInformationsDossier.Ouvrir(parametres);
        VueFiche Agir(string geste, object? valeur = null) => FicheInformationsDossier.Agir(session, geste, Valeur(valeur));
        static SectionFicheVue Section(VueFiche v, string table) => v.Sections.Single(s => s.Table == table);

        var (valeurs, tout) = ToutLire(lues);
        var lignes = lues.Blocs.Sum(b => b.Lignes.Length);
        var cases = sections.Sum(s => s.Champs.Length * Math.Max(1, lues.Blocs.Single(b => b.Table == s.Table).Lignes.Length));
        var remplies = valeurs.Values.Count(v => v.Length > 0);
        var v0 = FicheInformationsDossier.Vue(session);
        exiger(v0 is { DuGreffe: true, LectureSeule: true, Champs: 523, Blocs: 31, Etapes: 6, Absents.Length: 0, Remplissage: { Choix: 0, GuidePossible: false } } && v0.Lignes == lignes
               && (v0.Remplissage.Remplis, v0.Remplissage.ASaisir, v0.Remplissage.Total) == (remplies, cases - remplies, cases) && remplies > 100,
            $"fiche : « Renseignés {v0.Remplissage?.Remplis} », « À saisir {v0.Remplissage?.ASaisir} », « Tous {v0.Remplissage?.Total} » comptent les valeurs lues, ligne par ligne ({lignes} lignes)");
        exiger(tout.Frise!.Pas.Sum(p => p.Remplis) == remplies && tout.Frise.Pas.Sum(p => p.Total) == cases && tout.Frise.Pas.Sum(p => p.Blocs) == 31 && tout.Frise.Pas[0] is { Jauge: > 0, Etat: "encours" }
               && v0.Frise!.Pas.All(p => tout.Frise.Pas.Any(t => (t.Titre, t.Remplis, t.Total) == (p.Titre, p.Remplis, p.Total))),
            $"fiche : les jauges des étapes comptent les mêmes, sur « Renseignés » comme sur « Tous » ({string.Join(" · ", tout.Frise.Pas.Select(p => $"{p.Titre} {p.Remplis}/{p.Total}"))})");
        var personnes = Agir("etape", Array.FindIndex(v0.Frise!.Pas, p => p.Titre == "Personnes liées"));
        var dirigeants = Section(personnes, "DIRIGEANT");
        exiger(dirigeants is { NbLignes: 5, Champs.Length: 0 } && dirigeants.Lignes.Select(l => l.Rang).SequenceEqual([1, 2, 3, 4, 5]) && dirigeants.Lignes.All(l => l.Champs.All(c => c.Valeur.Length > 0))
               && dirigeants.Lignes[0].Champs.Single(c => c.Libelle == "Adresse") is { Valeur: "10 Rue du Stade 38000 GRENOBLE", TitreColonne: "En base : DIRIGEANT.DRGNT_ID_ADRBS" },
            "fiche : les cinq dirigeants, numérotés, avec leurs champs renseignés et la vraie colonne en infobulle");

        var puente = Agir("filtre", "puente");
        exiger(puente.Sections.Select(s => s.Table).SequenceEqual(["OBSERVATION_RCS", "DIRIGEANT", "DIRIGEANT_PP"]) && Section(puente, "DIRIGEANT") is { NbLignes: 5, Lignes: [{ Rang: 4 }] },
            $"filtre : un nom retrouve la personne dans tous les blocs, à sa place ({string.Join(", ", puente.Sections.Select(s => s.Titre))})");
        exiger(Agir("filtre", "804054021").Sections is [{ Table: "DOSSIER_RCS", Champs: [{ Valeur: "804 054 021" }] }] && Agir("filtre", "president").Sections.Any(s => s.Table == "DIRIGEANT"),
            "filtre : un SIREN collé, un mot sans accent");
        Agir("filtre", "");

        // ---- Lecture seule : rien ne s'écrit, pas même par la saisie guidée. Une demande part de la valeur de la base.
        var rang = Array.FindIndex(sections, x => x.Table == "DIRIGEANT");
        Agir("etape", Array.FindIndex(v0.Frise!.Pas, p => p.Titre == "Personnes liées"));
        object Entree(string valeur) => new { s = rang, l = 101, c = Array.FindIndex(sections[rang].Champs, x => x.Colonne == "DATE_ENTREE"), valeur };
        static string DateEntree(VueFiche v, int ligne) => Section(v, "DIRIGEANT").Lignes.Single(l => l.L == ligne).Champs.Single(c => c.Cle.EndsWith(".DATE_ENTREE", StringComparison.Ordinal)).Valeur;
        exiger(DateEntree(Agir("saisir", Entree("01/01/2000")), 101) == "21/12/2015" && Agir("guide") is { Guide: null, Remplissage.Guide: false }, "lecture seule : une saisie est sans effet, la saisie guidée ne s'ouvre pas");
        exiger(Agir("demanderModification") is { LectureSeule: false, Verrou: { DuGreffe: true, EnEdition: true, EnAttente: false } },
            "le geste ouvre un brouillon sur la fiche du greffe");
        exiger(DateEntree(Agir("saisir", Entree("01/01/2000")), 101) == "01/01/2000"
               && DateEntree(Agir("annulerEdition"), 101) == "21/12/2015", "annuler retrouve la valeur en vigueur de la bonne ligne");
        Agir("demanderModification");
        Agir("saisir", Entree("31/02/2025"));
        Task<VueFiche> Envoyer() => FicheInformationsDossier.AgirAsync(session, "envoyerDemande", Valeur(null));
        exiger(await Envoyer() is { Verrou: { EnEdition: true, Brouillon: 1, Erreur.Length: > 0, EnAttente: false } },
            "date invalide : pas de faux succès et le brouillon reste corrigeable");
        Agir("saisir", Entree("23/12/2015"));
        Agir("saisir", new { s = 0, c = Array.FindIndex(sections[0].Champs, x => x.Colonne == "PROVISOIREMENT_SANS"), valeur = "Oui" });
        var depose = await Envoyer();
        exiger(depose is { LectureSeule: true, Verrou: { EnAttente: true, Attente: 2, EnEdition: false, Demande: { Destinataire: "banc.chef", PeutDecider: false } } }
            && DateEntree(depose, 101) == "21/12/2015", "envoi au responsable : deux champs en attente, la fiche garde la valeur en vigueur");
        // Une affaire de démonstration au même numéro n'attend rien, et n'a aucune de ces valeurs.
        var exemple = FicheInformationsDossier.Ouvrir(Parametres(null, lues.Numero));
        exiger(FicheInformationsDossier.Vue(exemple) is { DuGreffe: false, Lignes: 0, Verrou.EnAttente: false, Remplissage: { Remplis: 0, Total: 523, GuidePossible: true } }, "la démonstration au même numéro : 523 champs vides, aucune demande en attente, comme avant");
        FicheInformationsDossier.Fermer(exemple);
        FicheInformationsDossier.Fermer(session);
    }
}
