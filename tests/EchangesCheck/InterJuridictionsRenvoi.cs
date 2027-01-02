using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

// CE QU'UN AGENT MODIFIE APRÈS UN PREMIER ENVOI REPART LE SOIR (lot 29 du plan-30d57fd7), dans la base du soir de « EchangesCheck --interjct SOIR » où tout est déjà parti : les vrais gestes des écrans V3, puis le
// passage suivant. Chaque modification a son jumeau sans changement, qui ne repart pas. Une prévention et un dépôt modifiés ne repartent pas non plus : RIG v2 ne les envoie qu'à leur création.
internal static partial class BancDemat
{
    /// <summary>Un geste joué sur une ligne déjà partie, et le nombre de départs attendu le soir suivant.</summary>
    private sealed record GesteDuSoir(string Quoi, string Code, int Ligne, int Attendus);

    private static async Task RenvoiDuSoirAsync(string cn, Func<Task> passer, DateTime maintenant, Action<bool, string> exiger)
    {
        // Le numéro d'une demande et d'une arrivée, l'agent et ses droits : ce que tout geste d'écran demande à la base du greffe.
        await Jouer(cn, """
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD') INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive) VALUES ('banc.renvoi', 'BANC', 'Renvoi', 'BANCREN', 'M.', '3801', (SELECT TOP (1) Id FROM soc.Service), 0);
            IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = 'BANC_RENVOI') INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_RENVOI', 'Banc du renvoi');
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_RENVOI' FROM soc.Compte WHERE CompteWindows = 'banc.renvoi';
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) SELECT f.Code, f.Code, 'EXE', 0 FROM (VALUES ('XLIENPC'), ('XLIENPR')) AS f(Code) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction AS x WHERE x.Code = f.Code);
            INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_RENVOI', 'XLIENPC'), ('BANC_RENVOI', 'XLIENPR');
            """);
        var agent = new Appelant((int)(await Lignes(cn, "SELECT Id i FROM soc.Compte WHERE CompteWindows = 'banc.renvoi'")).Single()["i"]!, "banc.renvoi", "M. Banc", false, false, false);
        var numeros = new DistributeurNumeros();
        await using var base3 = new SqlConnection(cn);
        await base3.OpenAsync();
        Task<ResultatGeste> Ecran(string ecran, Func<GesteEnCours, CancellationToken, Task<IssueGeste>> jouer, GesteEcran geste) => EcrivainsEcrans.JouerAsync(ecran, ecran, jouer, base3, geste, agent, maintenant, numeros, default);
        // Un geste hors saisie : le même code que l'écran, par la même porte d'écriture.
        Task<ResultatGeste> Porte(string quoi, Func<GesteEnCours, Task> ecrire) => Ecran(quoi, async (g, _) => { await ecrire(g); return IssueGeste.Ecrit(quoi, [], new TraceGeste("affaire", quoi, "0", "a modifie", null, null)); },
            new GesteEcran(TypeGeste.Modifier, [], new Dictionary<string, string>()));
        async Task<int> Partis(string code, int ligne) => Convert.ToInt32((await Lignes(cn, $"SELECT COUNT(*) n FROM edi.FluxSortant WHERE CodeEdi = 'INTERJCT_{code}' AND RigId = {ligne} AND Etat = 2")).Single()["n"], CultureInfo.InvariantCulture);
        async Task<List<int>> Parties(string code, string table, string marque, string et = "1 = 1") => [.. (await Lignes(cn,
            $"SELECT t.Id i FROM {table} AS t WHERE t.{marque} = 1 AND {et} AND EXISTS (SELECT 1 FROM edi.FluxSortant AS x WHERE x.CodeEdi = 'INTERJCT_{code}' AND x.RigId = t.Id AND x.Etat = 2) ORDER BY t.Id")).Select(l => (int)l["i"]!)];

        var suivis = new List<(GesteDuSoir Geste, int Avant)>();
        var pris = new HashSet<(string, int)>();
        // La première ligne que l'écran accepte (la base du soir n'a pas les listes de chaque ligne tirée) ; refusé : l'écran dit pourquoi, rien n'est écrit.
        async Task Essayer(string quoi, string code, IEnumerable<int> lignes, int attendus, Func<int, Task<(bool Joue, string Dit)>> jouer)
        {
            var refus = new List<string>();
            foreach (var ligne in lignes.Where(l => !pris.Contains((code, l))))
            {
                var avant = await Partis(code, ligne);
                var (joue, dit) = await jouer(ligne);
                if (!joue) { refus.Add($"{ligne} : {dit}"); continue; }
                pris.Add((code, ligne));
                suivis.Add((new(quoi, code, ligne, attendus), avant));
                return;
            }
            exiger(false, $"renvoi, {quoi} : aucune ligne déjà partie ne s'y prête" + string.Concat(refus.Distinct().Take(6).Select(r => "\n    " + r)));
        }
        static (bool, string) Fait(ResultatGeste r) => (r.Fait, r.Message);
        static (bool, string) Refuse(ResultatGeste r, string message) => (!r.Fait && r.Message.Contains(message, StringComparison.Ordinal), r.Message);

        // 1. L'AUDIENCE : la fiche d'une audience (EcritureAudiences), une case changée, puis rien de changé.
        async Task<ResultatGeste> Audience(int id, bool changer)
        {
            var a = (await Lignes(cn, $"SELECT DateAudience d, Heure h, TypeAudience t, Chambre c, Section s, TypesClassementAdmis k, EstPublique p, EstNonDisponibleWeb w FROM pcol.Audience WHERE Id = {id}")).Single();
            string T(string c) => Convert.ToString(a[c], CultureInfo.InvariantCulture)?.Trim() ?? "";
            static string Case(bool oui) => oui ? "oui" : "non";
            return await Ecran(EcritureAudiences.Ecran, EcritureAudiences.JouerAsync, new GesteEcran(TypeGeste.Modifier, [id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>
            {
                [RoutesCreationAudience.ChampDate] = ((DateTime)a["d"]!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [RoutesCreationAudience.ChampHeure] = T("h"), [RoutesCreationAudience.ChampType] = T("t"),
                [RoutesCreationAudience.ChampChambre] = T("c"), [RoutesCreationAudience.ChampSection] = T("s"), [RoutesCreationAudience.ChampClassements] = T("k"), [RoutesCreationAudience.ChampPublique] = Case(a["p"] is true),
                [RoutesCreationAudience.ChampNonDisponibleWeb] = Case(a["w"] is true != changer),
            }));
        }
        // Sans affaire au rôle : rien d'autre que l'audience ne peut la remettre à diffuser.
        var audiences = await Parties("AUDIENCE", "pcol.Audience", "EstDiffusee", "NOT EXISTS (SELECT 1 FROM pcol.AppelAffaire AS p WHERE p.IdAudience = t.Id)");
        await Essayer("audience modifiée", "AUDIENCE", audiences, 1, async id => Fait(await Audience(id, changer: true)));
        await Essayer("audience ouverte et refermée", "AUDIENCE", audiences, 0, async id => Refuse(await Audience(id, changer: false), "Rien n'a changé"));

        // 2. L'AFFAIRE : rattachée à une procédure (« Corriger ou rattacher »), puis à une audience de plus (le retour d'audience) ; rattachée à la même, non.
        var affaires = await Parties("AFFAIRE", "pcol.Instance", "EstEnvoyeeExperian", "t.IdPrevention IS NULL");
        var procedure = (string)(await Lignes(cn, "SELECT TOP (1) NumeroProcedure n FROM pcol.ProcedureCollective GROUP BY NumeroProcedure HAVING COUNT(*) = 1 AND NumeroProcedure IS NOT NULL ORDER BY NumeroProcedure")).Single()["n"]!;
        Task<ResultatGeste> Rattacher(int id, string lien) => EcrivainsEcrans.JouerAsync(new EcrivainCorrections(), base3, new GesteEcran(TypeGeste.Confirmer, [LecteurCorrections.Lien + id.ToString(CultureInfo.InvariantCulture)],
            new Dictionary<string, string> { [GesteEcran.Cle(LecteurCorrections.Section, LecteurCorrections.ChampLien)] = lien, [GesteEcran.Cle(LecteurCorrections.Section, LecteurCorrections.ChampMotif)] = "Essai du banc" }), agent, maintenant, numeros, default);
        await Essayer("affaire rattachée à une procédure", "AFFAIRE", affaires, 1, async id => Fait(await Rattacher(id, procedure)));
        await Essayer("affaire rattachée à rien de neuf", "AFFAIRE", affaires, 0, async id =>
        {
            var lien = (await Lignes(cn, $"SELECT p.NumeroProcedure n FROM pcol.Instance AS i LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure WHERE i.Id = {id}")).Single()["n"] as string;
            return Refuse(await Rattacher(id, lien ?? ""), lien is null ? "Choisissez la procédure" : "déjà liée");
        });
        await Essayer("affaire appelée à une audience de plus", "AFFAIRE", affaires, 1, async id =>
        {
            var appel = (await Lignes(cn, $"SELECT TOP (1) i.NumeroRole r, (SELECT COUNT(*) FROM pcol.AppelAffaire AS p WHERE p.IdInstance = i.Id) n, a.Id a, (SELECT TOP (1) Code FROM pcol.TypeClassement ORDER BY Code) k FROM pcol.Instance AS i CROSS JOIN pcol.Audience AS a WHERE i.Id = {id} ORDER BY a.Id")).Single();
            return Fait(await Porte("l'appel", g => EcrivainRetourAudience.InsererAppelAsync(g, id, (string)appel["r"]!, (int)appel["n"]! + 1, (int)appel["a"]!, null, (string)appel["k"]!, "audience du banc", default)));
        });

        // 3. LA PROCÉDURE : sa fiche (la date de cessation), puis son client (la fiche client) ; la même date, non.
        var procedures = await Parties("AFFAIRE_PC", "pcol.ProcedureCollective", "EstEnvoyeeExperian", "t.DateCessationPaiements IS NOT NULL");
        async Task<ResultatGeste> Fiche(string id, Dictionary<string, string> valeurs)
        {
            var nu = await EcrivainsEcrans.JouerAsync(new EcrivainProceduresCollectives(), base3, new GesteEcran(TypeGeste.Enregistrer, [id], valeurs), agent, maintenant, numeros, default);
            // Hors forfait, l'agent décoche la facturation, comme dans RIG v2.
            return nu.Fait || nu.Message.Contains("Aucun champ", StringComparison.Ordinal) ? nu : await EcrivainsEcrans.JouerAsync(new EcrivainProceduresCollectives(), base3,
                new GesteEcran(TypeGeste.Enregistrer, [id], new Dictionary<string, string>(valeurs) { [GesteEcran.Cle("Facturation", "Rien à facturer")] = "oui" }), agent, maintenant, numeros, default);
        }
        async Task<ResultatGeste> Cessation(int id, int jours) => await Fiche($"P-{id}", new()
        {
            [GesteEcran.Cle("Procédure", "Date de cessation des paiements")] = ((DateTime)(await Lignes(cn, $"SELECT DateCessationPaiements d FROM pcol.ProcedureCollective WHERE Id = {id}")).Single()["d"]!).AddDays(jours).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });
        await Jouer(cn, "UPDATE pcol.ProcedureCollective SET EstEnvoyeeInfogreffe = 1");
        await Essayer("procédure modifiée sur sa fiche", "AFFAIRE_PC", procedures, 1, async id => Fait(await Cessation(id, -1)));
        await Essayer("procédure ouverte et refermée", "AFFAIRE_PC", procedures, 0, async id => Refuse(await Cessation(id, 0), "Aucun champ n'est modifié"));
        // Le client n'est pas dans ce que l'interconnexion reçoit : la procédure est remise à envoyer, comme dans RIG v2, mais un contenu identique au dernier envoi ne part pas deux fois (FluxSortants.DejaPrepareAsync).
        await Essayer("procédure reliée à son client", "AFFAIRE_PC", procedures, 0, async id =>
        {
            var numero = (string)(await Lignes(cn, $"SELECT NumeroProcedure n FROM pcol.ProcedureCollective WHERE Id = {id}")).Single()["n"]!;
            await Jouer(cn, "IF NOT EXISTS (SELECT 1 FROM fac.Client WHERE NumeroCompte = 'BANCREN') INSERT INTO fac.Client (NumeroCompte, TypeClient, Statut, IdIdentite) SELECT TOP (1) 'BANCREN', 'D', 'A', Id FROM rcs.Identite ORDER BY Id");
            var client = (int)(await Lignes(cn, "SELECT Id i FROM fac.Client WHERE NumeroCompte = 'BANCREN'")).Single()["i"]!;
            return Fait(await Porte("le client", g => EcritureClients.LierProcedureAsync(g, client, numero, "", default)));
        });
        var remises = (await Lignes(cn, "SELECT Id i, EstEnvoyeeExperian e FROM pcol.ProcedureCollective WHERE EstEnvoyeeInfogreffe = 0")).ToDictionary(l => (int)l["i"]!, l => l["e"] is false);
        var modifiees = suivis.Where(s => s.Geste.Code == "AFFAIRE_PC" && s.Geste.Quoi != "procédure ouverte et refermée").Select(s => s.Geste.Ligne).Order().ToList();
        exiger(modifiees.Count == 2 && modifiees.SequenceEqual(remises.Keys.Order()) && remises.Values.All(r => r), $"renvoi : les deux procédures modifiées sont remises aux deux envois, elles seules ({remises.Count})");

        // 4. LE DÉPÔT et LA PRÉVENTION : modifiés sur la fiche de la procédure, ils ne repartent pas (DepotPC.cs:245-262, Prevention.cs:2388 : ni déclencheur, ni remise à zéro).
        var depots = await Parties("AFFAIRE_DEP", "pcol.DepotProcedure", "EstEnvoyeExperian");
        await Essayer("dépôt modifié", "AFFAIRE_DEP", depots, 0, async id =>
        {
            var d = (await Lignes(cn, $"""
                SELECT r.IdProcedure p, r.Rang n, d.DateDepot j FROM pcol.DepotProcedure AS d JOIN (SELECT ev.Id, ev.IdProcedure, CONVERT(int, ROW_NUMBER() OVER (PARTITION BY ev.IdProcedure ORDER BY {EvenementsSaisisPcV2.Ordre})) Rang FROM pcol.Evenement AS ev WHERE ev.TypeEvenement IS NOT NULL) AS r
                  ON r.Id = d.IdEvenement WHERE d.Id = {id}
                """)).Single();
            var r = await Fiche($"P-{d["p"]}", new() { [GesteEcran.Cle("Événements", EvenementsSaisisPcV2.ChampNumero)] = Convert.ToString(d["n"], CultureInfo.InvariantCulture)!, [GesteEcran.Cle("Événements", "Nouvelle date du dépôt")] = ((DateTime)d["j"]!).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
            return (r.Fait && (DateTime)(await Lignes(cn, $"SELECT DateDepot j FROM pcol.DepotProcedure WHERE Id = {id}")).Single()["j"]! > (DateTime)d["j"]!, r.Message);
        });
        await Jouer(cn, "INSERT INTO jeu.PreventionV2 (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_TYPE_PRV, PREVE_DATE_OUVERTURE, PREVE_COMPTEUR_MAJ) VALUES (990000001, '2027V99001', 'PREVENTION DU BANC', '1', '20260115', 1)");
        await Jouer(cn, "UPDATE pcol.Prevention SET EstEnvoyeeExperian = 1, IdAdresse = (SELECT TOP (1) Id FROM rcs.Adresse ORDER BY Id), IdDossier = (SELECT TOP (1) Id FROM rcs.Dossier ORDER BY Id) WHERE Id = 990000001");
        var prevention = await Fiche("R-990000001", new() { [GesteEcran.Cle("Procédure", "Date d'ouverture")] = "2026-01-20" });
        var p = (await Lignes(cn, "SELECT DateOuverture d, EstEnvoyeeExperian e FROM pcol.Prevention WHERE Id = 990000001")).Single();
        exiger(prevention.Fait && (DateTime)p["d"]! == new DateTime(2026, 1, 20) && p["e"] is true, $"renvoi : une prévention modifiée ne repart pas, RIG v2 ne l'envoie qu'à sa création ({prevention.Message})");

        // 5. LE SOIR SUIVANT.
        await passer();
        foreach (var (g, avant) in suivis)
        {
            var partis = await Partis(g.Code, g.Ligne) - avant;
            exiger(partis == g.Attendus, $"renvoi, {g.Quoi} : {partis} départ(s) le soir suivant, {g.Attendus} attendu(s) (ligne {g.Ligne})");
        }
        // 6. Et le soir d'après, sans geste : plus rien.
        var total = (await Lignes(cn, "SELECT COUNT(*) n FROM edi.FluxSortant")).Single()["n"];
        await passer();
        exiger(Equals(total, (await Lignes(cn, "SELECT COUNT(*) n FROM edi.FluxSortant")).Single()["n"]), "renvoi : le soir d'après, sans geste, rien ne repart");
    }
}
