using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

// ============================================================ 10. UN GREFFE QUI A PLUS DE COMMANDES QUE LE PLAFOND DE LA LISTE (lot 4 du plan
// « Commandes web : automate de traitement + écrans réussies / ratées / manuelles », plan-e1519f1d, 03/12/2026). Sur des bases JETABLES et le
// vrai serveur en memoire, 815 commandes -- 700 a traiter anciennes, 70 validees recentes (60 par l'automate), 15 rejetees, 20 en attente,
// 10 saisies au guichet dont 4 a l'etat S -- ouvertes par le PONT (Pont/EcranCommandesWebBase.cs) comme l'ecran les ouvre :
//   - les TUILES, les ETIQUETTES de famille, le petit texte des tuiles et les STATISTIQUES de l'automate sont les vrais totaux, recomptes
//     ici par une requete independante (la definition des tableaux du plan : MAN -> manuelles, T -> attente, V -> validee, le reste -> a
//     traiter) ;
//   - chaque TABLEAU lit SES lignes : « À traiter » la plus ancienne d'abord, « Validée » la plus recemment traitee d'abord, « Commandes
//     manuelles » la plus recemment saisie d'abord ; au-dela du plafond, l'ecran le dit et la recherche atteint les autres ;
//   - la LOUPE (la pilule) cherche dans toute la base, avec la syntaxe de NéoRIG : ses comptes sont ceux de TraitementCommandes.Correspond
//     joue sur TOUTES les commandes ;
//   - le DETAIL ouvert se ferme quand le filtre exclut sa commande, reste ouvert sinon ; une enveloppe montre ses membres d'un autre tableau.
// Il faut le SQL Server de developpement : « docker compose up -d ». Identifiants des jeux : 3 580 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si la lecture etait fausse :
//   - les 200 commandes a traiter les plus RECENTES (au-dela des 500 plus anciennes) portent 150 ratees de l'automate, et les 70 validees
//     sont recentes : une lecture plafonnee aux 500 plus anciennes, tous etats confondus, compterait « À traiter » 500, « Validée » 0,
//     10 ratees et aucune reussie ;
//   - « IG-00699-VOL » (la plus recente a traiter) et l'enveloppe « IG-ENV-1 » (commande 600 a traiter, son membre valide) : hors des 500
//     premieres lignes, une recherche faite sur les lignes lues ne les trouverait pas ;
//   - les dates de commande des validees DECROISSENT quand leurs dates de traitement croissent : un tri par date de commande mettrait la
//     derniere traitee (IG-V069) en bas ;
//   - la commande ouverte puis exclue par la pilule : un detail qui ne suit pas le filtre resterait ouvert.
// fix-ok: banc neuf, ecrit en trois retouches (oracle des dates, assertions du plafond) ; ce qu'il eprouve est mesure : RIG_DEV complet porte
// 3 490 commandes (SQL-DEV, 03/12/2026) et l'ecran n'en lisait que les 500 plus anciennes.
internal static class BancVolume
{
    private const string Greffe = "9358", Agent = "banc.volume";
    private const int IdV2Agent = 3580001, Base = 3580000;

    /// <summary>Le manque de la marche du debiteur et un refus du serveur, tels que l'automate les note (Metier/EscalierCommande.cs).</summary>
    private const string DebiteurNonRetenu = "Retenez le débiteur dans le rapprochement pour rattacher la commande.";
    private const string Refus = "Refus du serveur (banc du volume).";

    /// <summary>Des denominations qui eprouvent la loupe : accents, mots composes, mots exacts, chiffres ; une vide (certificat commande par SIREN).</summary>
    private static readonly string[] Noms =
    [
        "BOULANGERIE DU PORT", "SOCIÉTÉ GÉNÉRALE DES EAUX", "JEAN-PAUL MARTIN", "PAUL JEAN", "L'ÉPI D'OR SARL", "VICTIMES & PRÉJUDICES",
        "PIZZAS DU SUD", "PIZZA NAPOLI", "GARAGE JEAN PAUL", "", "SARL ALPINS PRIMEURS", "HOLDING 3305",
    ];

    private sealed record Ligne(int Id, string Origine, string Reference, string Suivi, DateTime Date, int Famille, string Siren, string Nom,
                                string Etat, string? Motif, DateTime? Traitement);

    public static async Task JouerAsync(Action<bool, string> exiger, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "volume en base : " + quoi);

        await using var commune = await BaseJetable.CreerAsync("CwVolumeCommune");
        await using var greffe = await BaseJetable.CreerAsync("CwVolumeGreffe");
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
        Task Sql(string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(greffe.Connexion, sql, () => Executer(greffe.Connexion, sql, p));

        // L'agent, le compte de l'automate (auteur de ses passages au journal), le greffe au catalogue.
        await Sql("""
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES (@g, 'VOL', N'Commandes web');
            INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_VOLUME', 'Banc CommandesWeb');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT @idv2, @a, 'BANC', 'Volume', 'BVOL', 'M.', @g, Id, 0 FROM soc.Service;
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_VOLUME' FROM soc.Compte WHERE CompteWindows = @a;
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            VALUES (NULL, @automate, 'des commandes web', 'Automate', 'AUTOMATE', '', NULL, NULL, 1);
            """, ("@g", Greffe), ("@a", Agent), ("@idv2", IdV2Agent), ("@automate", AutomateCommandesWeb.CompteWindows));
        var serveurBancs = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        var authentification = new SqlConnectionStringBuilder(serveurBancs.ConnectionString);
        authentification.Remove("Data Source");
        await Executer(commune.Connexion,
            "INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
            "VALUES (@c, @n, @s, @v2, @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());",
            ("@c", Greffe), ("@n", "Greffe du banc du volume"), ("@s", serveurBancs.DataSource), ("@v2", "RIG_BANC_" + Greffe), ("@v3", greffe.Nom));

        // Les tables V2 que l'ecran lit, aux types de RIG_DEV (comme BaseRejet.cs).
        await Sql("""
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL,
                DMND_NOM_UTILISATEUR varchar(255) NULL, DMND_ID_UTLST int NULL, DMND_NUM_INDICATIF varchar(14) NULL,
                DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_EN_COURS bit NOT NULL, DMND_CODE_PROSS varchar(40) NULL);
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_ID_DMND int NOT NULL, CMDWB_ORIGINE varchar(3) NOT NULL,
                CMDWB_REFERENCE_COMMANDE varchar(100) NOT NULL, CMDWB_NUMERO_SUIVI varchar(100) NOT NULL, CMDWB_DATE_COMMANDE datetime NOT NULL,
                CMDWB_FAMILLE tinyint NOT NULL, CMDWB_TYPE_PRODUIT varchar(10) NOT NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL,
                CMDWB_NOM_REQUERANT varchar(255) NULL, CMDWB_FLUX varbinary(max) NULL, CMDWB_ETAT char(1) NOT NULL, CMDWB_MOTIF varchar(500) NULL,
                CMDWB_DATE_TRAITEMENT datetime NULL, CMDWB_ID_UTLST int NULL, CMDWB_DATE_MODIFICATION datetime NOT NULL);
            """);

        // ---- Le jeu : 815 commandes.
        int[] familles = [2, 5, 13, 11, 12];
        var lignes = new List<Ligne>();
        string Nom(int i) => Noms[i % Noms.Length] is { Length: > 0 } n ? $"{n} {i}" : "";
        var origineA = new DateTime(2024, 1, 1, 8, 0, 0);
        for (var i = 0; i < 700; i++)
            lignes.Add(new(Base + i, "IG", i switch { 600 => "IG-ENV-1", 601 or 602 => "IG-ENV-2", _ => $"IG-{i:D5}-VOL" }, $"52609{i:D8}",
                           origineA.AddHours(i), familles[i % 5], $"358{i:D6}", Nom(i), "A", null, null));
        for (var j = 0; j < 70; j++)
            lignes.Add(new(Base + 1000 + j, "IG", j == 5 ? "IG-ENV-1" : $"IG-V{j:D3}", $"52610{j:D8}", new DateTime(2026, 10, 1).AddHours(-j),
                           j % 2 == 0 ? 2 : 5, $"359{j:D6}", Nom(j + 3), "V", null, new DateTime(2026, 11, 1).AddHours(j)));
        for (var j = 0; j < 15; j++)
            lignes.Add(new(Base + 2000 + j, "IG", $"IG-R{j:D3}", $"52611{j:D8}", new DateTime(2026, 11, 10).AddHours(j), 5, $"360{j:D6}",
                           Nom(j + 5), "R", "Hors ressort", new DateTime(2026, 11, 12)));
        for (var j = 0; j < 20; j++)
            lignes.Add(new(Base + 3000 + j, "IG", $"IG-T{j:D3}", $"52612{j:D8}", new DateTime(2026, 10, 1).AddHours(j), 13, $"361{j:D6}",
                           Nom(j + 7), "T", "Dernière formalité trop récente", null));
        (string Etat, DateTime Date)[] manuelles =
        [
            ("S", new(2026, 12, 1)), ("S", new(2026, 12, 2)), ("S", new(2026, 12, 3)), ("S", new(2026, 12, 4)),
            ("V", new(2026, 11, 20)), ("V", new(2026, 11, 21)), ("V", new(2026, 11, 22)), ("A", new(2026, 11, 25)), ("A", new(2026, 11, 26)),
            ("R", new(2026, 11, 3)),
        ];
        for (var j = 0; j < manuelles.Length; j++)
            lignes.Add(new(Base + 4000 + j, "MAN", $"MAN-{j:D4}", j == 0 ? "" : j.ToString(CultureInfo.InvariantCulture), manuelles[j].Date, 2,
                           $"362{j:D6}", Nom(j), manuelles[j].Etat, null, manuelles[j].Etat is "V" or "R" ? manuelles[j].Date.AddHours(1) : null));
        foreach (var paquet in lignes.Chunk(100))
        {
            var valeurs = string.Join(",\n", paquet.Select((l, k) =>
                $"(@id{k}, 3580999, @o{k}, @r{k}, @s{k}, @d{k}, @f{k}, 'FA-CF', @siren{k}, @n{k}, @e{k}, @m{k}, @t{k}, @d{k})"));
            var p = paquet.SelectMany((l, k) => new (string, object?)[]
            {
                ($"@id{k}", l.Id), ($"@o{k}", l.Origine), ($"@r{k}", l.Reference), ($"@s{k}", l.Suivi), ($"@d{k}", l.Date), ($"@f{k}", l.Famille),
                ($"@siren{k}", l.Siren), ($"@n{k}", l.Nom.Length == 0 ? null : l.Nom), ($"@e{k}", l.Etat), ($"@m{k}", l.Motif), ($"@t{k}", l.Traitement),
            }).ToArray();
            await Sql($"""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ID_DMND, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI,
                    CMDWB_DATE_COMMANDE, CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_ETAT, CMDWB_MOTIF,
                    CMDWB_DATE_TRAITEMENT, CMDWB_DATE_MODIFICATION)
                VALUES {valeurs}
                """, p);
        }

        // ---- Les passages de l'automate (le journal des gestes, comme AutomateCommandesWeb.NoterAsync les ecrit) : les 60 premieres validees
        //      d'abord ratees PUIS reussies (le dernier passage compte) ; 150 ratees parmi les 200 a traiter les plus recentes, 10 parmi les
        //      plus anciennes.
        var passages = new List<(int Id, bool Reussi, string Raison, int Candidats)>();
        for (var j = 0; j < 60; j++) passages.Add((Base + 1000 + j, false, DebiteurNonRetenu, 0));
        for (var j = 0; j < 60; j++) passages.Add((Base + 1000 + j, true, "", 1));
        for (var i = 550; i < 700; i++)
            passages.Add((Base + i, false, (i % 3) switch { 0 => DebiteurNonRetenu, 1 => DebiteurNonRetenu, _ => SessionCommandesWeb.SansTypesRecus },
                          (i % 3) switch { 0 => 0, 1 => 3, _ => 1 }));
        for (var i = 0; i < 10; i++) passages.Add((Base + i, false, Refus, 1));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var paquet in passages.Chunk(100))
        {
            var valeurs = string.Join(",\n", paquet.Select((_, k) =>
                $"('v3', (SELECT Id FROM soc.Compte WHERE CompteWindows = @automate), 'Automate des commandes web', @ecran, 'demande', @objet{k}, @id{k}, @v{k}, @apres{k})"));
            var p = paquet.SelectMany((x, k) => new (string, object?)[]
            {
                ($"@objet{k}", $"la commande web {x.Id}"), ($"@id{k}", x.Id.ToString(CultureInfo.InvariantCulture)),
                ($"@v{k}", x.Reussi ? "a valide" : "a ouvert"),
                ($"@apres{k}", JsonSerializer.Serialize(new { x.Reussi, Famille = "", CodeFamille = 2, Reference = "", x.Raison, x.Candidats }, json)),
            }).Append(("@automate", AutomateCommandesWeb.CompteWindows)).Append(("@ecran", AutomateCommandesWeb.Ecran)).ToArray();
            await Sql($"""
                INSERT INTO soc.Journal (Source, IdAgent, Agent, Ecran, Famille, Objet, IdObjet, Verbe, Apres)
                VALUES {valeurs}
                """, p);
        }

        // ---- L'ORACLE : les totaux recomptes par une requete independante du serveur, selon la definition des tableaux du plan.
        var attendu = new Dictionary<string, int>();
        await using (var cn = new SqlConnection(greffe.Connexion))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("""
                SELECT CASE WHEN CMDWB_ORIGINE = 'MAN' THEN 'Manuelles' WHEN CMDWB_ETAT = 'T' THEN 'EnAttente' WHEN CMDWB_ETAT = 'V' THEN 'Validee'
                            ELSE 'ATraiter' END, COUNT(*)
                FROM v2.COMMANDE_WEB GROUP BY CASE WHEN CMDWB_ORIGINE = 'MAN' THEN 'Manuelles' WHEN CMDWB_ETAT = 'T' THEN 'EnAttente'
                                                   WHEN CMDWB_ETAT = 'V' THEN 'Validee' ELSE 'ATraiter' END
                """, cn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) attendu[r.GetString(0)] = r.GetInt32(1);
        }
        Exiger(attendu.GetValueOrDefault("ATraiter") == 715 && attendu.GetValueOrDefault("EnAttente") == 20
               && attendu.GetValueOrDefault("Validee") == 70 && attendu.GetValueOrDefault("Manuelles") == 10,
            $"le jeu : 715 a traiter (700 A + 15 R), 20 en attente, 70 validees, 10 manuelles (recompte : {string.Join(", ", attendu)})");

        // ---- Le vrai serveur en memoire et le pont.
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Critical);
            s.Configuration["ConnectionStrings:RigV3"] = commune.Connexion;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();
        Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, Agent);
        ClientServeur client;
        try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
        finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
        JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        string Tuiles(VueCommandesWeb v) => string.Join(" ", v.Tuiles.Select(t => $"{t.Etat}={t.Nombre}"));
        int Tuile(VueCommandesWeb v, string tableau) => v.Tuiles.Single(t => t.Etat == tableau).Nombre;

        var vue = await EcranCommandesWeb.OuvrirAsync(client, Greffe);
        Task<VueCommandesWeb> Geste(string geste, object? valeur = null) => EcranCommandesWeb.AgirAsync(client, Greffe, vue.Session, geste, V(valeur));
        try
        {
            // --- 1. Les tuiles et leur petit texte : les vrais totaux.
            Exiger(Tuile(vue, "ATraiter") == attendu["ATraiter"] && Tuile(vue, "EnAttente") == attendu["EnAttente"]
                   && Tuile(vue, "Validee") == attendu["Validee"] && Tuile(vue, "Manuelles") == attendu["Manuelles"],
                $"les tuiles comptent TOUTES les commandes, pas les 500 plus anciennes lues (lu : {Tuiles(vue)})");
            Exiger(vue.Tuiles.Single(t => t.Etat == "ATraiter").Detail == "dont 15 rejetée(s)"
                   && vue.Tuiles.Single(t => t.Etat == "Validee").Detail == "dont 60 par l'automate",
                $"le petit texte des tuiles : 15 rejetees, 60 validees par l'automate (lu : {string.Join(" | ", vue.Tuiles.Select(t => t.Detail))})");

            // --- 2. Les etiquettes de famille du tableau « À traiter ».
            string Etiquettes(VueCommandesWeb v) => string.Join(" ", v.Etiquettes.Select(e => $"{(e.Famille.Length == 0 ? "Toutes" : e.Famille)}={e.Nombre}"));
            Exiger(Etiquettes(vue) == "Toutes=715 EtatEndettement=140 EtatEndettementNonInscrit=140 EtatEndettementRequisition=140 Faillite=155 NonOpposition=140",
                $"les etiquettes de famille comptent tout le tableau (lu : {Etiquettes(vue)})");

            // --- 3. Les statistiques de l'automate : ses derniers passages sur TOUTES les commandes recues.
            var s = vue.Statistiques;
            var raisons = s is null ? "" : string.Join(" | ", s.Raisons.Select(r => $"{r.Texte}={r.Nombre}/{r.Part}"));
            Exiger(s is { Reussies: 60, Ratees: 160, Taux: 27, NonPassees: 540 }
                   && raisons == $"Aucun débiteur trouvé=50/100 | Aucun type d'inscription reçu=50/100 | Plusieurs débiteurs possibles=50/100 | {Refus}=10/20",
                $"statistiques : 60 reussies, 160 ratees, 27 %, 540 pas encore passees, raisons classees (lu : {s?.Reussies}/{s?.Ratees}/{s?.Taux}/{s?.NonPassees} ; {raisons})");

            // --- 4. « À traiter » : la plus ancienne d'abord, au plus le plafond.
            Exiger(vue.Lignes.Length == LectureCommandesWeb.Plafond && vue.Lignes[0].Reference == "IG-00000-VOL" && vue.Lignes[^1].Reference == "IG-00499-VOL",
                $"« À traiter » : les {LectureCommandesWeb.Plafond} plus anciennes, de IG-00000-VOL a IG-00499-VOL (lu : {vue.Lignes.Length}, "
                + $"{vue.Lignes.FirstOrDefault()?.Reference} .. {vue.Lignes.LastOrDefault()?.Reference})");
            Exiger(vue.Plafond == "500 premières sur 715, les plus anciennes d'abord : la recherche atteint les autres.",
                $"l'ecran dit le plafond du tableau coupe (lu : « {vue.Plafond} »)");

            // --- 5. « Validée » : la plus recemment TRAITEE d'abord, validee par l'automate ou par un agent.
            var validee = await Geste("ChoisirOnglet", "Validee");
            Exiger(validee.Lignes.Length == 70 && validee.Lignes[0].Reference == "IG-V069" && validee.Lignes[^1].Reference == "IG-V000" && validee.Plafond is null
                   && validee.Lignes.Single(l => l.Reference == "IG-V059").ValideePar == SessionCommandesWeb.Automate
                   && validee.Lignes.Single(l => l.Reference == "IG-V069").ValideePar == "—",
                $"« Validée » : les 70, la derniere traitee (IG-V069) en tete, « Automate » pour les siennes (lu : {validee.Lignes.Length}, "
                + $"{validee.Lignes.FirstOrDefault()?.Reference} .. {validee.Lignes.LastOrDefault()?.Reference})");

            // --- 6. « Commandes manuelles » : les saisies au guichet, l'etat S (« Saisie manuelle ») compris, la plus recente d'abord.
            var manuelle = await Geste("ChoisirOnglet", "Manuelles");
            Exiger(manuelle.Lignes.Length == 10 && manuelle.Lignes[0].Reference == "MAN-0003"
                   && manuelle.Lignes.Count(l => l.Etat == TraitementCommandes.Libelle(EtatCommande.SaisieManuelle)) == 4,
                $"« Commandes manuelles » : les 10 saisies au guichet, les 4 a l'etat S comprises, MAN-0003 en tete (lu : {manuelle.Lignes.Length}, "
                + $"{manuelle.Lignes.FirstOrDefault()?.Reference}, {string.Join(",", manuelle.Lignes.Select(l => l.Etat))})");

            // --- 7. La recherche atteint les commandes au-dela du plafond.
            await Geste("ChoisirOnglet", "ATraiter");
            var loin = await Geste("FiltrerRapide", "IG-00699-VOL");
            Exiger(loin.Lignes.Select(l => l.Reference).SequenceEqual(["IG-00699-VOL"]) && Tuile(loin, "ATraiter") == 1,
                $"la pilule trouve IG-00699-VOL, la plus recente a traiter, hors des 500 premieres (lu : {Tuiles(loin)} ; "
                + $"{string.Join(",", loin.Lignes.Select(l => l.Reference))})");

            // --- 7 bis. Deux frappes lancees sans attendre (le fil de la fenetre n'attend pas la fin d'un geste) : la seconde gagne.
            var premiere = Geste("FiltrerRapide", "IG-00698-VOL");
            var seconde = Geste("FiltrerRapide", "IG-00699-VOL");
            await Task.WhenAll(premiere, seconde);
            var derniere = await Geste("FermerMessage");
            Exiger(seconde.Result.Lignes.Select(l => l.Reference).SequenceEqual(["IG-00699-VOL"])
                   && derniere.Lignes.Select(l => l.Reference).SequenceEqual(["IG-00699-VOL"]) && derniere.Rapide == "IG-00699-VOL",
                $"deux frappes croisees : la vue de la derniere (IG-00699-VOL) reste (lu : {string.Join(",", seconde.Result.Lignes.Select(l => l.Reference))} "
                + $"puis {string.Join(",", derniere.Lignes.Select(l => l.Reference))})");

            // --- 8. Le detail suit le filtre : ferme quand la pilule exclut sa commande, ouvert quand elle la garde.
            var ouverte = await Geste("Choisir", Base + 699);
            var exclue = await Geste("FiltrerRapide", "IG-00698-VOL");
            Exiger(ouverte.Panneau?.Id == Base + 699 && exclue.Panneau is null && exclue.Lignes.Select(l => l.Id).SequenceEqual([Base + 698]),
                $"la commande ouverte (699) que la pilule exclut ferme son detail (lu : {ouverte.Panneau?.Id} puis {exclue.Panneau?.Id})");
            await Geste("Choisir", Base + 698);
            var gardee = await Geste("FiltrerRapide", "IG-0069");
            Exiger(gardee.Panneau?.Id == Base + 698 && gardee.Lignes.Length == 10,
                $"la commande ouverte (698) que la pilule garde reste ouverte (lu : {gardee.Panneau?.Id}, {gardee.Lignes.Length} ligne(s))");
            await Geste("FermerPanneau");

            // --- 9. L'etiquette filtre le tableau sur TOUTE la base.
            await Geste("FiltrerRapide", "");
            var faillite = await Geste("ChoisirFamille", nameof(FamilleCommande.Faillite));
            Exiger(faillite.Lignes.Length == 155 && faillite.Lignes.All(l => l.Type == TraitementCommandes.Libelle(FamilleCommande.Faillite))
                   && faillite.Lignes[0].Reference == "IG-00001-VOL" && Tuile(faillite, "ATraiter") == 155 && Tuile(faillite, "Validee") == 35,
                $"l'etiquette « non-faillite » : les 155 du tableau (140 a traiter, 15 rejetees), tuiles recomptees (lu : {faillite.Lignes.Length}, {Tuiles(faillite)})");
            await Geste("ChoisirFamille", nameof(FamilleCommande.Faillite));

            // --- 10. L'enveloppe d'une commande hors des 500 premieres : ses membres d'un autre tableau se voient et s'ouvrent.
            await Geste("FiltrerRapide", "IG-ENV-1");
            var env = await Geste("Choisir", Base + 600);
            var membre = await Geste("Choisir", Base + 1005);
            // Le detail liste les AUTRES membres de l'enveloppe (VuePanneau : la commande ouverte n'y est pas).
            Exiger(env.Panneau?.Id == Base + 600 && env.Panneau.Enveloppe?.Membres.Select(m => m.Id).SequenceEqual([Base + 1005]) == true
                   && membre.Tableau == "Validee" && membre.Panneau?.Id == Base + 1005,
                $"l'enveloppe IG-ENV-1 : la commande 600 a traiter montre son membre valide 1005 ; le membre s'ouvre dans « Validée » "
                + $"(lu : {string.Join(",", env.Panneau?.Enveloppe?.Membres.Select(m => m.Id) ?? [])} ; {membre.Tableau}, {membre.Panneau?.Id})");
            await Geste("FermerPanneau");
            await Geste("ChoisirOnglet", "ATraiter");

            // --- 11. La loupe en base : pour chaque saisie, chaque tuile compte ce que TraitementCommandes.Correspond trouve sur TOUTES les
            //         commandes (la syntaxe de NéoRIG : mots contenus, "mots exacts", SIREN, SIRET, NIC, « + »), accents et casse neutres.
            List<CommandeRecue> toutes;
            await using (var cn = new SqlConnection(greffe.Connexion))
            {
                await cn.OpenAsync();
                toutes = [.. (await LectureCommandesWeb.LireAsync(cn, CancellationToken.None, int.MaxValue)).Lignes.Select(c => new CommandeRecue
                {
                    Id = c.Id, Reference = c.Reference, NumeroSuivi = c.NumeroSuivi, Siren = c.Siren, Denomination = c.Denomination,
                    Date = c.DateCommande ?? DateTime.MinValue, DateTraitement = c.DateTraitement,
                    Origine = c.Origine == "MAN" ? OrigineCommande.Guichet : OrigineCommande.Infogreffe,
                    Etat = c.Etat switch { "T" => EtatCommande.EnAttente, "V" => EtatCommande.Validee, "R" => EtatCommande.Rejetee, "S" => EtatCommande.SaisieManuelle, _ => EtatCommande.ATraiter },
                })];
            }
            Exiger(toutes.Count == 815, $"toutes les commandes relues pour l'oracle de la loupe (lu : {toutes.Count})");
            string[] saisies =
            [
                "sarl", "\"jean paul\"", "société", "societe generale", "\"victimes prejudices\"", "\"pizza\"", "pizza", "358000123", "358 000 123",
                "35800012300015", "358000123 00015", "3305", "IG-0012 + sarl", "\"IG-00012-VOL\"", "00012", "jean", "epi", "\"l'épi d'or\"",
                "MAN-000", "\"358 000 123\"", "port + boulangerie", "IG-V0", "36",
            ];
            foreach (var saisie in saisies)
            {
                var lu = await Geste("FiltrerRapide", saisie);
                var trouvees = toutes.Where(c => TraitementCommandes.Correspond(c, saisie)).ToList();
                var oracle = string.Join(" ", Enum.GetValues<TableauCommandes>().Select(t => $"{t}={trouvees.Count(c => TraitementCommandes.Tableau(c) == t)}"));
                var lignesOracle = TraitementCommandes.Ordonner(trouvees.Where(c => TraitementCommandes.Tableau(c) == TableauCommandes.ATraiter),
                                                                TableauCommandes.ATraiter).Take(LectureCommandesWeb.Plafond).Select(c => c.Id);
                Exiger(Tuiles(lu) == oracle && lu.Lignes.Select(l => l.Id).SequenceEqual(lignesOracle),
                    $"loupe « {saisie} » : tuiles et lignes de TraitementCommandes.Correspond sur toute la base (oracle : {oracle} ; lu : {Tuiles(lu)}, "
                    + $"{lu.Lignes.Length} ligne(s))");
            }
            await Geste("FiltrerRapide", "");
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }
    }
}
