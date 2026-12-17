using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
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
        await ExecuterAsync(cn, await File.ReadAllTextAsync(Path.Combine(racine, "tests", "EcransMainBaseCheck", "Jeux", "informations-dossier.sql")));
        Task<InformationsDossierLues?> Lire(string numero) => LectureInformationsDossier.LireAsync(cn, numero, CancellationToken.None);
        static string Prix(decimal montant) => montant.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"));

        // ---- Les 523 champs de la fiche ont leur colonne : celle que ColonnesRig nomme, dans les tables de RIG v2.
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT TABLE_NAME + '.' + COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'v2'", cn))
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) colonnes.Add(r.GetString(0));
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
        exiger(Noms("MENTION_OBSERVATION").SequenceEqual(["Mention F14/011542 du 12/08/2014 — ZZZ", "Mention F15/006134 du 31/03/2015 — Changement de dirigeant", "Mention J16/1 du 01/01/2016", "Mention"])
               && Noms("OBSERVATION_RCS").SequenceEqual(["Mention F14/011542 du 12/08/2014", "Mention F15/006134 du 31/03/2015"]) && Noms("OFFICE_PC").SequenceEqual(["Mention J16/1 du 01/01/2016"])
               && Bloc("OFFICE_AUTRE").Single().Valeurs["TEXTE_MENTION"] == "Autre mention d'office" && Bloc("MENTION_SPECIAL").Single() is { Nom: "Mention J16/1 du 01/01/2016" } ms && ms.Valeurs["DUREE_INTERDICTION"] == "18",
            $"mentions : dans leur ordre, un code sans libellé reste tel quel, chaque texte porte le nom de sa mention ({string.Join(" | ", Noms("MENTION_OBSERVATION"))})");
        exiger(Noms("EXERCICE").SequenceEqual(["Exercice clos le 30/06/2016", "Exercice clos le 30/06/2015"]), "exercices : le plus récent d'abord");
        exiger(Noms("ACTIVITE").SequenceEqual(["Activité de l'inscrit", "Etbls principal de la PM — LE STADE", "Etbls principal de la PM — LE STADE"])
               && Bloc("ACTIVITE").Select(a => a.Valeurs["ACTIVITE_DECLAREE"]).SequenceEqual(["Club de football", "Organisation de rencontres", "Restauration rapide"]),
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
        exiger((modalites.Nom, modalites.Valeurs["CAPITAL_PCT_TOTAL"], modalites.Valeurs.GetValueOrDefault("CAP_DIRECT_TOTAL")) == ("ROSNOBLET Stéphane", "33,3333", "50"),
            "bénéficiaire : ses pourcentages, même ceux dont RIG v2 écrit la colonne en minuscules (BENMC_CAP_DIRECT_total)");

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

        LaFiche(lu);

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
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte;
            """, ("@g", Greffe), ("@a", agent));
        var parRoute = (await http.GetFromJsonAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(Greffe, "2014 B 00001"), json))!.Informations!;
        exiger(JsonSerializer.Serialize(parRoute, json) == JsonSerializer.Serialize(lu, json), "route des informations : ce que lit la lecture");
        exiger((await http.GetFromJsonAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(Greffe, "2026B09999"), json))!.Informations is null, "route : un numéro inconnu n'est pas une panne, la réponse le dit");
        exiger((await http.GetAsync(RoutesInformationsDossier.Pour(GreffeAbsent, "2014B00001"))).StatusCode == HttpStatusCode.NotFound, "route : greffe absent -> 404, sans repli");
        exiger(await LectureEcransMain.LireAsync(client, Greffe, "ces informations", (s, g) => s.LireAsync<InformationsDossierDemande>(RoutesInformationsDossier.Pour(g, "2026A00002"))) is { DuServeur: true, Valeur.Informations.Id: 2 },
            "pont : la même lecture par le client de l'application");

        // ---- Une base à qui il manque une table et une colonne : la fiche le dit, au lieu de champs vides « à saisir ».
        await ExecuterAsync(cn, "DROP TABLE v2.TNS; ALTER TABLE v2.DIRIGEANT DROP COLUMN DRGNT_ADRESSE_OCCULTEE;");
        var (_, incomplete) = ToutLire((await Lire("2014B00001"))!);
        exiger(incomplete.Absents.SequenceEqual(["Travailleur non salarié", "Dirigeants : Occulter adresse domicile"]), $"une table et une colonne que la base n'a pas se nomment ({string.Join(", ", incomplete.Absents)})");
    }

    /// <summary>La fiche de ces informations, geste par geste, comme la page la pilote (Pont/FicheInformationsDossier.cs).</summary>
    private void LaFiche(InformationsDossierLues lues)
    {
        var sections = InformationsDossier.Sections;
        var session = FicheInformationsDossier.Ouvrir(Parametres(lues, lues.Numero));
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
        var demande = Agir("demanderModification");
        exiger(demande is { LectureSeule: false, Verrou: { EnEdition: true, Brouillon: 0 }, Remplissage.GuidePossible: true } && DateEntree(demande, 101) == "21/12/2015", "« Demander une modification » : la valeur de la base est la valeur de départ");
        var modifiee = Agir("saisir", Entree("22/12/2015"));
        exiger(modifiee.Verrou!.Brouillon == 1 && DateEntree(modifiee, 101) == "22/12/2015" && DateEntree(modifiee, 100) == "21/12/2015" && modifiee.Remplissage!.Remplis == remplies,
            "la demande porte sur CETTE ligne : l'autre dirigeant garde sa date, les compteurs restent ceux de la base");
        exiger(Agir("saisir", Entree("21/12/2015")).Verrou!.Brouillon == 0, "revenir à la valeur de la base retire le champ de la demande");
        Agir("saisir", Entree("23/12/2015"));
        exiger(Agir("guide").Guide is { Libelle.Length: > 0 } && Agir("validerGuide", "valeur guidée").Verrou!.Brouillon == 2, "en demande, la saisie guidée écrit dans la demande, pas dans l'historique du poste");
        Agir("guide");
        var envoyee = Agir("envoyerDemande");
        exiger(envoyee is { LectureSeule: true, Verrou: { EnAttente: true, Attente: 2 } } && DateEntree(envoyee, 101) == "21/12/2015", "demande envoyée : la fiche montre toujours ce que la base a");
        // Une affaire de démonstration au même numéro n'attend rien, et n'a aucune de ces valeurs.
        var exemple = FicheInformationsDossier.Ouvrir(Parametres(null, lues.Numero));
        exiger(FicheInformationsDossier.Vue(exemple) is { DuGreffe: false, Lignes: 0, Verrou.EnAttente: false, Remplissage: { Remplis: 0, Total: 523, GuidePossible: true } }, "la démonstration au même numéro : 523 champs vides, aucune demande en attente, comme avant");
        FicheInformationsDossier.Fermer(exemple);
        FicheInformationsDossier.Fermer(session);
    }
}
