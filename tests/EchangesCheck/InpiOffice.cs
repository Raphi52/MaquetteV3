using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

// Les inscriptions d'office envoyées à l'INPI (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/InpiOffice.cs).
//   1. un jeu fabriqué : chaque refus et son jumeau accepté, la coupure entre les deux bases, l'envoi contre la doublure locale (InpiConnecteur.cs) ;
//   2. avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : TOUS les envois de RIG v2 pour 3801, refaits depuis les données du dossier remis à son état du jour. Le JSON est comparé à l'octet quand
//      RIG v2 l'a gardé, la référence (numéro de chrono, dates, nombre de mentions) pour les autres.
internal static partial class BancDemat
{
    public static async Task OfficeAsync(string racine, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("InpiOfficeEdi");
        await using var greffe = await BaseJetable.CreerAsync("InpiOfficeGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        await Jouer(cn, string.Concat(new[] { "rcs.Dossier", "rcs.Action", "rcs.InscriptionRegistre", "rcs.EvenementRegistre", "rcs.TypeEvenementRegistre", "rcs.Mention" }.Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await using var baseGreffe = new SqlConnection(cn);
        await baseGreffe.OpenAsync();
        await using var baseCommune = new SqlConnection(edi);
        await baseCommune.OpenAsync();
        await OfficeFabriqueAsync(cn, edi, baseGreffe, baseCommune, (ok, quoi) => exiger(ok, "inscriptions d'office, " + quoi));
        if (reelles) await OfficeReelAsync(cn, baseGreffe, exiger);
    }

    private static async Task ViderOfficeAsync(string cn) => await Jouer(cn, "DELETE FROM rcs.Mention; DELETE FROM rcs.EvenementRegistre; DELETE FROM rcs.Action; DELETE FROM rcs.InscriptionRegistre; DELETE FROM rcs.Dossier; DELETE FROM rcs.TypeEvenementRegistre; DELETE FROM rcs.PassageCfe;");

    private static async Task OfficeFabriqueAsync(string cn, string edi, SqlConnection greffe, SqlConnection commune, Action<bool, string> exiger)
    {
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        // Dossier 1 : une mention (10), une radiation (20) et sa levée (30), trois formalités d'office ; dossier 2 : une mention, faite par un agent (type « M2 »).
        await ViderOfficeAsync(cn);
        await Jouer(cn, """
            INSERT INTO rcs.TypeEvenementRegistre (Code, Libelle, TypeInscription) VALUES ('JGLJ', 'x', 'M'), ('RO43', 'x', 'R'), ('RMROF', 'x', 'M');
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier, EtatInpi, DateRadiation)
            VALUES (1, 1, 'B1', '2020B00001', '111111111', '20200101', 'X', '20260110', '5', 'AEnvoyer', '20260112'), (2, 2, 'B1', '2020B00002', '222222222', '20200101', 'X', '20260110', '1', NULL, NULL);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.CentreFormalites (Code, Libelle) SELECT 'G', 'Greffe' WHERE NOT EXISTS (SELECT 1 FROM rcs.CentreFormalites WHERE Code = 'G');
            INSERT INTO rcs.TypeLiasse (Code, Libelle) SELECT x.c, x.c FROM (VALUES ('O'), ('M2')) x(c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeLiasse t WHERE t.Code = x.c);
            SET IDENTITY_INSERT rcs.PassageCfe ON;
            INSERT INTO rcs.PassageCfe (Id, CentreFormalites, TypeLiasse) VALUES (10, 'G', 'O'), (20, 'G', 'O'), (30, 'G', 'O'), (40, 'G', 'M2');
            SET IDENTITY_INSERT rcs.PassageCfe OFF;
            SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
            INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite, EtatEnvoiInpi) VALUES (10, 'F26/000001', 'M', '20260110 08:00', NULL), (20, 'F26/000002', 'R', '20260112 09:30:05', 'AEnvoyer'),
                (30, 'F26/000003', 'M', '20260113 10:00', 'AEnvoyer'), (40, 'F26/000004', 'M', '20260113 11:00', 'AEnvoyer');
            SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
            SET IDENTITY_INSERT rcs.Action ON;
            INSERT INTO rcs.Action (Id, IdDossier, IdPassageCfe, IdInscriptionRegistre, CodeProcessus, EtatAction) VALUES (10, 1, 10, 10, 'MOF', '2'), (20, 1, 20, 20, 'ROF', '2'), (30, 1, 30, 30, 'MOF', '2'), (40, 2, 40, 40, 'MB1', '2');
            SET IDENTITY_INSERT rcs.Action OFF;
            INSERT INTO rcs.EvenementRegistre (IdAction, Ordre, TypeEvenement, DateEffet) VALUES (10, 1, 'JGLJ', '20260109'), (20, 1, 'RO43', '20260112'), (30, 1, 'RMROF', '20260113');
            INSERT INTO rcs.Mention (IdDossier, IdAction, Ordre, TypeMention, EstDiffusable, Texte) VALUES (1, 10, 1, 'PCOLL', 1, N'Jugement du 09/01/2026' + CHAR(13) + CHAR(10) + N'ouvrant une « procédure ».'), (1, 10, 2, 'PCOLL', 0, N'tue'),
                (1, 20, 1, 'RADOF', 1, N'Radiation.'), (1, 30, 1, 'MORAP', 0, N'Radiation rapportée.'), (2, 40, 1, 'PCOLL', 1, N'Agent.');
            """);
        var le = new DateTime(2026, 1, 13, 21, 0, 0);
        ConcurrentDictionary<(string, int), bool>? jour = null;
        Task<IReadOnlyList<string>> Preparer() => InpiOffice.PreparerAsync(greffe, commune, Greffe, () => le, jour, default);
        async Task<string> Json(string code, int id) => Encoding.UTF8.GetString((byte[])(await Scalaire(edi, $"SELECT TOP (1) Contenu FROM edi.FichierSortant f WHERE CodeEdi = '{code}' AND Nom LIKE '%[_]{id}' ORDER BY Id DESC"))!);

        // Éteint par défaut ; envoyer exige l'adresse et le compte.
        InpiOffice Ouvrir(params (string Cle, string Valeur)[] r) => new(null!, new BaseRig(edi), null!, new(), new ConfigurationBuilder().AddInMemoryCollection(r.ToDictionary(x => x.Cle, x => (string?)x.Valeur)).Build());
        static bool Refuse(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
        exiger(!Ouvrir().EstActif(Greffe) && !Ouvrir((InpiOffice.CleEnvoyer, "oui")).EstActif(Greffe) && Ouvrir((InpiOffice.CleGreffes, Greffe)).EstActif(Greffe)
            && Refuse(() => Ouvrir((InpiOffice.CleGreffes, Greffe), (InpiOffice.CleEnvoyer, "oui"))), "éteintes par défaut ; préparer ne demande aucune adresse, envoyer sans adresse est refusé au démarrage");

        // La levée attend sa radiation : préparées le même soir, la radiation passe d'abord et la levée suit.
        await Jouer(cn, "UPDATE rcs.Mention SET EstDiffusable = 0 WHERE IdAction = 20");
        var erreurs = await Preparer();
        exiger(erreurs.Count == 2 && erreurs[0].Contains("n'est pas diffusable") && erreurs[1].Contains("antérieure et en attente") && await N(edi, "edi.FichierSortant") == 1 && await N(cn, "rcs.InscriptionRegistre WHERE EtatEnvoiInpi = 'AEnvoyer'") == 3,
            "radiation non diffusable : dite, elle attend, et sa levée ne la double pas");
        jour = new();
        await Preparer();
        exiger((await Preparer()).Count == 0, "une inscription refusée n'est dite qu'une fois par jour");
        jour = null;
        await Jouer(cn, "UPDATE rcs.Mention SET EstDiffusable = 1 WHERE IdAction = 20");
        exiger((await Preparer()).Count == 0 && await N(edi, "edi.FichierSortant") == 3 && await N(cn, "rcs.InscriptionRegistre WHERE EtatEnvoiInpi = 'Envoye'") == 2, "jumeau : diffusable, la radiation part, puis sa levée ; celle d'un agent (hors office) ne part pas");
        exiger(await Json(InpiOffice.Mof, 1) == "{\n    \"dateAjout\": \"2026-01-13\",\n    \"event\": \"MO_08\",\n    \"mentions\": [\n        {\n            \"dateEffet\": \"2026-01-09\",\n            \"texte\": \"Jugement du 09\\/01\\/2026\\u000d\\u000aouvrant une « procédure ».\"\n        }\n    ],\n    \"observations\": \"\",\n    \"piecesJointes\": null,\n    \"siren\": \"111111111\",\n    \"numGreffe\": \"G3801\"\n}",
            "les mentions d'un dossier : la mention non diffusable tue, l'écriture de RIG v2");
        exiger((await Json(InpiOffice.Lrof, 30)).Contains("\"dateEffetRadiation\": \"2026-01-12\"") && (string)(await Scalaire(edi, "SELECT Reference FROM edi.FluxSortant WHERE CodeEdi = 'INPI_IO_ROF'"))! ==
            "CodeMention=RA_04;TypeInscription=radiation;NumChrono=F26/000002;DateFormalite=12/01/2026 (09:30:05);Dossier=2020B00001;Siren=111111111;DateRadiation=12/01/2026", "la levée dit la radiation qu'elle annule ; la référence de RIG v2");
        exiger((await Preparer()).Count == 0 && await N(edi, "edi.FichierSortant") == 3, "un second passage ne prépare rien");
        await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = 'AEnvoyer' WHERE Id = 1");
        await Preparer();   // la mention de la radiation est devenue diffusable : le dossier a changé, il repart
        await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = 'AEnvoyer' WHERE Id = 1");
        await Preparer();
        exiger(await N(edi, "edi.FichierSortant") == 4 && await N(cn, "rcs.Dossier WHERE EtatInpi = 'Envoye'") == 1, "coupure entre les deux bases : le même contenu n'est pas préparé deux fois");
        await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = 'AEnvoyer' WHERE Id = 1; INSERT INTO rcs.Mention (IdDossier, IdAction, Ordre, TypeMention, EstDiffusable, Texte) VALUES (1, 10, 3, 'PCOLL', 1, N'Autre.')");
        await Preparer();
        exiger(await N(edi, "edi.FichierSortant") == 5, "jumeau : une mention de plus, un nouvel envoi");
        await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = 'AEnvoyer', Siren = '' WHERE Id = 1");
        exiger((await Preparer()).Single().Contains("SIREN"), "un dossier sans SIREN est dit, rien ne part");

        // L'ENVOI, contre la doublure locale.
        using var inpi = new DoublureInpi();
        var api = RecuperationInpi.Connexion(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [RecuperationInpi.CleAdresse] = inpi.Adresse, [RecuperationInpi.CleConnexion] = "/connexion", [RecuperationInpi.CleIdentifiant] = "essai", [RecuperationInpi.CleMotDePasse] = "essai", [RecuperationInpi.CleAttente] = "0"
        }).Build(), null);
        Task<IReadOnlyList<string>> Envoyer(string pour = Greffe) => InpiOffice.EnvoyerAsync(commune, api, pour, "/api/simplified_formalities", () => le, default);
        async Task Garder(int combien) => await Jouer(edi, $"UPDATE edi.FluxSortant SET IdFichier = NULL; DELETE FROM edi.Transport; UPDATE edi.FichierSortant SET Etat = 1, Erreur = NULL; UPDATE f SET IdFichier = s.Id FROM edi.FluxSortant f JOIN (SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) r FROM edi.FluxSortant) n ON n.Id = f.Id JOIN (SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) r FROM edi.FichierSortant) s ON s.r = n.r AND s.r <= {combien};");
        await Garder(4);
        exiger((await Envoyer("6901")).Count == 0 && inpi.Reponses.IsEmpty, "envoi : un autre greffe n'envoie pas les nôtres");
        inpi.JetonsRefuses = 1;
        exiger((await Envoyer()).Count == 0 && (await Envoyer()).Count == 0 && inpi.Reponses.Count == 4 && inpi.Reponses.All(r => r.Methode == "POST" && r.Chemin == "/api/simplified_formalities") && await N(edi, "edi.FichierSortant WHERE Etat = 3") == 4,
            "envoi : chacune une fois, jeton périmé redemandé");
        inpi.Reponses.Clear();
        await Garder(1);
        inpi.AccuseSansReponse = true;
        exiger((await Envoyer()).Single().Contains("vérifier chez l'INPI") && (await Envoyer()).Count == 0 && inpi.Reponses.Count == 1 && await N(edi, "edi.FichierSortant WHERE Etat = 8 AND Erreur LIKE 'Parti sans réponse%'") == 1,
            "réponse perdue : l'INPI l'a peut-être, elle n'est jamais renvoyée seule");
        inpi.Reponses.Clear();
        await Garder(1);
        await Jouer(edi, "INSERT INTO edi.Transport (IdFichier, Empreinte, Dossier, ReserveLe) SELECT IdFichier, HASHBYTES('SHA2_256', 'x'), 'x', SYSDATETIME() FROM edi.FluxSortant WHERE IdFichier IS NOT NULL");
        exiger((await Envoyer()).Single().Contains("vérifier chez l'INPI") && inpi.Reponses.IsEmpty, "serveur arrêté pendant l'appel : pas de second envoi");
        await Garder(2);
        inpi.JetonsRefuses = 5;
        exiger((await Envoyer()).Single().Contains("rien n'est parti") && inpi.Reponses.IsEmpty && await N(edi, "edi.Transport") == 0, "jumeau : jeton refusé, rien n'est parti");
        inpi.JetonsRefuses = 0;
        exiger((await Envoyer()).Count == 0 && inpi.Reponses.Count == 2, "et le passage suivant recommence seul");
        inpi.Reponses.Clear();
        await Garder(2);
        inpi.RefusReponse = "La réactivation d'une entreprise hors du ressort est impossible";
        erreurs = await Envoyer();
        inpi.RefusReponse = null;
        exiger(erreurs.Count == 2 && !erreurs.Any(e => e.Contains("ressort")) && inpi.Reponses.Count == 2 && (await Envoyer()).Count == 0 && await N(edi, "edi.FichierSortant WHERE Etat = 8 AND Erreur LIKE '%ressort%'") == 2,
            "refus de l'INPI : le fichier garde la raison, l'envoi suivant part quand même, rien ne repart seul");
        await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = NULL; UPDATE rcs.InscriptionRegistre SET EtatEnvoiInpi = 'AEnvoyer' WHERE Id = 20; UPDATE rcs.Dossier SET Siren = '111111111' WHERE Id = 1");
        await Preparer();
        exiger(await N(edi, "edi.FichierSortant") == 6, "une inscription refusée par l'INPI et remise à envoyer repart, même inchangée");
        var ferme = RecuperationInpi.Connexion(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [RecuperationInpi.CleAdresse] = "http://127.0.0.1:9", [RecuperationInpi.CleConnexion] = "/connexion", [RecuperationInpi.CleIdentifiant] = "essai", [RecuperationInpi.CleMotDePasse] = "essai", [RecuperationInpi.CleAttente] = "0"
        }).Build(), null);
        exiger((await InpiOffice.EnvoyerAsync(commune, ferme, Greffe, "/api/simplified_formalities", () => le, default)).Single().Contains("rien n'est parti") && await N(edi, "edi.FichierSortant WHERE Etat = 1") >= 1, "INPI éteint : rien ne part, rien ne se perd");
    }

    /// <summary>Tous les envois de 3801. Le dossier est remis à son état du jour : les inscriptions postérieures à l'envoi en sont retirées ; une radiation levée depuis reprend sa date.</summary>
    private static async Task OfficeReelAsync(string cn, SqlConnection greffe, Action<bool, string> exiger)
    {
        string Source(string table) => Registre.Tables.Single(t => t.V2 == table).SourceV2;
        var envois = await Lignes(EdiDev, "SELECT FLUSOR_ID_FLUSOR flux, FLUSOR_CODE_EDI code, FLUSOR_RIG_ID rig, FLUSOR_REFERENCE r, FLUSOR_DATE_CREATION le, FLUSOR_FLUX x FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI LIKE 'INPI[_]IO[_]%' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_ETAT = 2");
        await ViderOfficeAsync(cn);
        await VerserAsync(cn, "rcs.TypeEvenementRegistre", "SELECT RTRIM(R_CODEEVENEM_VALEUR) Code, R_CODEEVENEM_LIBELLE_ECRAN Libelle, RTRIM(R_CODEEVENEM_TYPE_INS_RCS) TypeInscription FROM dbo.CODE_EVENEMENT_RCS");
        var bilan = new List<(string Code, bool Garde, string? Ecart)>();
        var masquees = new Dictionary<string, int>();
        foreach (var lot in envois.Chunk(300))
        {
            await Jouer(cn, "DELETE FROM rcs.Mention; DELETE FROM rcs.EvenementRegistre; DELETE FROM rcs.Action; DELETE FROM rcs.InscriptionRegistre; DELETE FROM rcs.Dossier; DELETE FROM rcs.PassageCfe;");
            string Rig(bool mof) => string.Join(",", lot.Where(e => (string)e["code"]! == InpiOffice.Mof == mof).Select(e => e["rig"]).Append(0));
            var dossiers = string.Join(",", (await Lignes(RigDev, $"SELECT DISTINCT ACTRC_ID_DSRCS d FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({Rig(true)}) OR ACTRC_ID_INSRC IN ({Rig(false)})")).Select(l => l["d"]));
            async Task Charger(string v2, string v3, string filtre)
            {
                var carte = Registre.Tables.Single(t => t.V2 == v2);
                await VerserAsync(cn, v3, $"SELECT * FROM ({Source(v2)}) s WHERE s.{filtre}");
            }
            var actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})";
            await Charger("DOSSIER_RCS", "rcs.Dossier", $"Id IN ({dossiers})");
            await Charger("INSCRIPTION_RCS", "rcs.InscriptionRegistre", $"Id IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))");
            await Charger("ACTION_RCS", "rcs.Action", $"IdDossier IN ({dossiers})");
            await Charger("EVENEMENT_RCS", "rcs.EvenementRegistre", $"IdAction IN ({actions})");
            await Charger("MENTION_OBSERVATION", "rcs.Mention", $"IdDossier IN ({dossiers})");
            await VerserAsync(cn, "rcs.PassageCfe", $"SELECT PSSGC_ID_PSSCF Id, PSSGC_CFE CentreFormalites, PSSGC_TYPE_LIASSE_CFE TypeLiasse FROM dbo.PASSAGE_CFE WHERE PSSGC_ID_PSSCF IN (SELECT ACTRC_ID_PSSCF FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))");
            await Jouer(cn, "UPDATE rcs.Dossier SET EtatInpi = NULL; UPDATE rcs.InscriptionRegistre SET EtatEnvoiInpi = NULL;");
            foreach (var e in lot.OrderByDescending(e => (DateTime)e["le"]!))
            {
                var (code, id, reference) = ((string)e["code"]!, Convert.ToInt32(e["rig"]), (string)e["r"]!);
                // Du plus récent au plus ancien : ce qui suit l'envoi s'efface pour de bon.
                await Jouer(cn, $"UPDATE a SET IdInscriptionRegistre = NULL, IdPassageCfe = NULL FROM rcs.Action a JOIN rcs.InscriptionRegistre i ON i.Id = a.IdInscriptionRegistre WHERE i.DateFormalite > '{((DateTime)e["le"]!).ToString("yyyyMMdd HH:mm:ss.fff", CultureInfo.InvariantCulture)}'");
                if (code == InpiOffice.Rof && new ParametresV2(reference).Lire("DateRadiation") is { } radie)
                    await Jouer(cn, $"UPDATE d SET DateRadiation = CONVERT(date, '{radie}', 103) FROM rcs.Dossier d JOIN rcs.Action a ON a.IdDossier = d.Id WHERE a.IdInscriptionRegistre = {id} AND d.DateRadiation IS NULL");
                string? ecart = null;
                // Une mention masquée APRÈS l'envoi (radiation rapportée, procédure close : l'agent la décoche) : RIG v2 l'avait envoyée. Second essai, compté à part, les mentions rendues diffusables.
                foreach (var rendues in new[] { false, true })
                try
                {
                    if (rendues && ecart is null) break;
                    if (rendues) await Jouer(cn, code == InpiOffice.Mof ? $"UPDATE rcs.Mention SET EstDiffusable = 1 WHERE IdDossier = {id}" : $"UPDATE m SET EstDiffusable = 1 FROM rcs.Mention m JOIN rcs.Action a ON a.Id = m.IdAction WHERE a.IdInscriptionRegistre = {id}");
                    ecart = null;
                    var (corps, r) = await InpiOffice.ComposerAsync(greffe, Greffe, code, id, default);
                    if (r != reference) ecart = $"référence « {reference} » → « {r} »";
                    else if (e["x"] is byte[] attendu && !attendu.AsSpan().SequenceEqual(InpiOffice.Octets(corps)))
                    {
                        var (a, b) = (Encoding.UTF8.GetString(attendu), Encoding.UTF8.GetString(InpiOffice.Octets(corps)));
                        var i = a.Zip(b).TakeWhile(z => z.First == z.Second).Count();
                        ecart = $"texte, au caractère {i} : « {Extrait(a, i)} » → « {Extrait(b, i)} »";
                    }
                    if (rendues && ecart is null) masquees[code] = masquees.GetValueOrDefault(code) + 1;
                }
                catch (InvalidDataException x) { ecart = "refusé : " + x.Message; }
                bilan.Add((code, e["x"] is not null, ecart));
                if (ecart is not null) Console.WriteLine($"  écart {code} {id}, flux {e["flux"]} : {ecart}");
            }
        }
        foreach (var (code, n) in masquees) Console.WriteLine($"  {code} : {n} identiques une fois rendues diffusables les mentions masquées depuis l'envoi");
        foreach (var g in bilan.GroupBy(b => (b.Code, b.Garde)).OrderBy(g => g.Key.Code).ThenByDescending(g => g.Key.Garde))
            exiger(g.Count(b => b.Ecart is null) >= 0.9 * g.Count(), $"inscriptions d'office, vrais envois de RIG v2, {g.Key.Code} : {g.Count(b => b.Ecart is null)}/{g.Count()} identiques {(g.Key.Garde ? "à l'octet, référence comprise" : "(référence seule, RIG v2 a vidé le contenu)")}");
        static string Extrait(string s, int i) => s[Math.Max(0, i - 30)..Math.Min(s.Length, i + 40)].Replace("\n", " ");
    }
}
