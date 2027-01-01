using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// LES DIVERGENCES SIGNALÉES AU PORTAIL DES BÉNÉFICIAIRES (BE_DIVERGENCE, lot 15 du plan-9ec7f16d, DivergencesBeneficiaires.cs) : « EchangesCheck --divergences ». Un jeu fabriqué tient la réception,
// les refus et leurs jumeaux, la coupure, l'acceptation d'office. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : chaque signalement que RIG v2 a gardé (DIVERGENCE_DEMAT.DIVDMT_JSON) est refait en zip,
// intégré, puis comparé à sa divergence, son point contesté, son rapport, sa demande, ses pièces et la référence de son flux.
internal static partial class BancDemat
{
    private static byte[] Json(object message) => JsonSerializer.SerializeToUtf8Bytes(message, new JsonSerializerOptions { WriteIndented = true });

    private static byte[] ZipDivergence(byte[] message, params (string Nom, byte[] Octets)[] pieces)
        => Zip([(DivergencesBeneficiaires.Message, message), (DivergencesBeneficiaires.Complet, message), .. pieces.Select(p => ("pj_" + p.Nom, p.Octets))]);

    private static async Task DivergencesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, string racineTest, DematReception eteinte, DematReception active, int nombre, Action<bool, string> exiger)
    {
        async Task<string> Integrer(string nom, byte[] zip)
        {
            var recu = await DivergencesBeneficiaires.RecevoirAsync(commune, Greffe, nom, zip, null, default);
            return recu.Erreur ?? string.Join(" ", await DivergencesBeneficiaires.IntegrerAsync(commune, greffe, Greffe, new DistributeurNumeros(), default));
        }
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        void Exiger(bool ok, string quoi) => exiger(ok, "divergences des bénéficiaires : " + quoi);

        var boite = Directory.CreateDirectory(Path.Combine(racineTest, DivergencesBeneficiaires.Code)).FullName;
        await File.WriteAllBytesAsync(Path.Combine(boite, "BEDIV_3801_1.zip"), []);
        await File.WriteAllBytesAsync(Path.Combine(boite, "BEDIV_6901_1.zip"), []);
        Exiger(!eteinte.FichiersEnAttente(Greffe).Any(f => f.Contains("BEDIV")) && active.FichiersEnAttente(Greffe).Count(f => f.Contains("BEDIV")) == 1, "éteintes par défaut ; actives, seules celles du greffe sont prises");

        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "rcs.EvenementRegistre", "rcs.InscriptionRegistre", "rcs.Depot", "rcs.ActeDepose", "rcs.BeneficiaireEffectif", "rcs.Divergence",
            "rcs.DivergenceDetail" }.Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await Jouer(cn, """
            DELETE FROM rcs.TypeDivergence; DELETE FROM rcs.MotifDivergence;
            INSERT INTO rcs.TypeDivergence (Code, Libelle, LibelleAbrege, Ordre, CodeInfogreffe) VALUES ('BE_DIV_ABS', 'Absence', 'Absence de bénéficiaire', 1, 1), ('BE_DIV_NOM', 'Nom', 'Nom du bénéficiaire', 2, 2), ('X1', 'X', 'X', 3, 7), ('X2', 'X', 'X', 4, 7);
            INSERT INTO rcs.MotifDivergence (Code, Libelle) VALUES ('DPABSBE', 'Déjà portée');
            IF NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = 'DBEN') INSERT INTO rcs.TypeEvenementRegistre (Code, Libelle) VALUES ('DBEN', 'Divergence');
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, Denomination, Patronyme, Prenoms) VALUES (1, 1, 'ESSAI SAS', NULL, NULL), (2, 2, NULL, 'ÉVRARD-DUMODÈLE', 'Léa Zoé'), (3, 3, 'AUTRE SARL', NULL, NULL);
            SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier, DateRadiation) VALUES
                (1, 1, 'B1', '2020B00001', '111111111', '20200101', 'X', GETDATE(), '1', NULL), (2, 1, 'B1', '2024B00001', '111111111', '20240101', 'X', GETDATE(), '1', '20240601'), (3, 3, 'B1', '2021B00003', '333333333', '20210101', 'X', GETDATE(), '1', NULL);
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (1, 1), (2, 1), (3, 3);
            SET IDENTITY_INSERT rcs.BeneficiaireEffectif ON;
            INSERT INTO rcs.BeneficiaireEffectif (Id, IdDossier, IdIdentite) VALUES (5, 1, 2);
            SET IDENTITY_INSERT rcs.BeneficiaireEffectif OFF;
            """);
        object Message(int id, string siren, string nature, string? nom, string? prenoms, int pieces = 0, string? version = "2.0") => new
        {
            id, transmitterSiren = "999999999", transmitter = "BANQUE D'ESSAI", siren, nature = "nature", codeNature = nature, description = "à vérifier", createdAt = "2026-01-12T10:11:12+01:00", clerkCode = Greffe,
            transmitterEmail = "essai@example.org", beneficiaryName = nom, beneficiaryFirstname = prenoms, documents = Enumerable.Range(1, pieces).Select(i => new { url = "u" + i, libelle = "l" + i }).ToArray(), denomination = "ESSAI SAS", version,
        };
        // Un pixel PNG, pour la conversion d'une image en PDF.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        var premier = ZipDivergence(Json(Message(10, "111111111", "2", "Evrard Dumodele", "LEA ZOE", 2)), ("statuts.pdf", Pdf("statuts")), ("photo.png", png));
        var erreur = await Integrer("BEDIV_3801_10.zip", premier);
        Exiger(erreur == "" && await N(cn, "rcs.Divergence d JOIN rcs.DivergenceDetail t ON t.IdDivergence = d.Id WHERE d.IdDossier = 1 AND d.Statut = -1 AND d.Origine = 'Signalement' AND d.Emetteur = 'Infogreffe' AND d.EtatAvancement = 'Enregistre' AND t.TypeDivergence = 'BE_DIV_NOM' AND t.IdBeneficiaireEffectif = 5") == 1
            && await N(cn, "rcs.DivergenceRapport") == 0, "le signalement va au dossier vivant et au bénéficiaire, retrouvé sans accent ni tiret ; rien à dire au rapport " + erreur);
        Exiger(await N(cn, "jeu.DemandeV2 q JOIN rcs.Divergence d ON d.IdDemande = q.DMND_ID_DMND AND q.DMND_ID_ACTRC = d.IdAction WHERE q.DMND_CODE_PROSS = 'DBEN' AND q.DMND_ETAT_DEMANDE = 'Q' AND q.DMND_NOM = 'ESSAI SAS - Signalement n° 10 (BANQUE D''ESSAI 999999999)'") == 1,
            "sa demande DBEN qualifiée porte le nom de RIG v2");
        Exiger((await Lignes(cn, "SELECT p.TypePiece t, p.NomFichier n FROM doc.Piece p JOIN v2.GED_RIG g ON g.GDRG_GUID_VIDIGED = p.GuidDocument AND g.GDRG_BASE_VIDIGED = 'BE_DIVERGENCE' WHERE p.EstDematerialisee = 1 AND p.NombrePages >= 1 ORDER BY p.Ordre")).Select(l => $"{l["t"]}:{l["n"]}")
            .SequenceEqual(["Synthese:Synthese_Signalement_Divergence_Be_10.pdf", "Justif:statuts.pdf", "Justif:photo.pdf"]), "la synthèse, puis les pièces, l'image comprise, en PDF dans la GED");
        var demandes = await N(cn, "jeu.DemandeV2");
        Exiger((await Integrer("BEDIV_3801_10.zip", premier)).Contains("déjà reçu"), "le même fichier est refusé");
        foreach (var (id, message, motif, quoi) in new (int, object, string, string)[]
        {
            (11, Message(11, "555555555", "2", "A", "B"), "Aucun dossier vivant", "société inconnue du greffe"), (12, Message(12, "111111111", "99", "A", "B"), "nature de divergence inconnue", "nature inconnue"),
            (13, Message(13, "111111111", "7", "A", "B"), "2 types de divergence", "nature en double dans la liste"), (14, Message(14, "111111111", "2", "A", "B", version: null), "ancienne version", "ancienne version du portail"),
            (15, Message(15, "", "2", "A", "B"), "siren", "sans SIREN"), (16, Message(16, "111111111", "2", "A", "B", 1), "annoncée", "pièce annoncée absente"),
        })
            Exiger((await Integrer($"BEDIV_3801_{id}.zip", ZipDivergence(Json(message)))).Contains(motif), $"refusé et dit : {quoi}");
        Exiger((await Integrer("BEDIV_3801_18.zip", ZipDivergence(Json(Message(17, "111111111", "2", "A", "B"))))).Contains("nom du fichier") && await N(cn, "jeu.DemandeV2") == demandes && await N(cn, "rcs.Divergence") == 1, "aucun de ces refus n'a rien écrit dans le greffe");
        // Coupure : la base du greffe a validé, pas la base commune.
        await Jouer(edi, "UPDATE edi.FluxEntrant SET Etat = 1, RigId = NULL WHERE CodeEdi = 'BE_DIVERGENCE' AND Etat = 2");
        var reprise = await DivergencesBeneficiaires.IntegrerAsync(commune, greffe, Greffe, new DistributeurNumeros(), default);
        Exiger(!reprise.Any() && await N(cn, "rcs.Divergence") == 1 && await N(edi, "edi.FluxEntrant WHERE CodeEdi = 'BE_DIVERGENCE' AND Etat = 2 AND RigId IS NOT NULL") == 1, "après une coupure, le flux se termine sans second signalement " + string.Join(" ", reprise));
        // L'absence de tout bénéficiaire, deux fois, sur un dossier sans déclaration : la seconde est acceptée d'office quand la première attend la société.
        await Integrer("BEDIV_3801_20.zip", ZipDivergence(Json(Message(20, "333333333", "1", null, null))));
        await Integrer("BEDIV_3801_21.zip", ZipDivergence(Json(Message(21, "333333333", "1", null, null))));
        Exiger(await N(cn, "rcs.Divergence WHERE IdDossier = 3 AND Statut = -1") == 2 && await N(cn, "rcs.DivergenceRapport WHERE CodeRapport = 5") == 1 && await N(cn, "rcs.DivergenceRapport WHERE CodeRapport = 6") == 0, "seconde absence, la première pas encore étudiée : le rapport le dit, sans l'accepter");
        await Jouer(cn, "UPDATE rcs.Divergence SET Statut = 0, EtatAvancement = 'Accepte' WHERE IdDossier = 3");
        await Integrer("BEDIV_3801_22.zip", ZipDivergence(Json(Message(22, "333333333", "1", null, null))));
        Exiger(await N(cn, "rcs.Divergence d JOIN jeu.DemandeV2 q ON q.DMND_ID_DMND = d.IdDemande WHERE d.IdDossier = 3 AND d.Statut = 2 AND d.EtatAvancement = 'Accepte' AND d.MotifDivergence = 'DPABSBE' AND d.EtatTraitement = 'AEnvoyer' AND q.DMND_ETAT_DEMANDE = 'V'") == 1,
            "l'absence déjà portée est acceptée d'office et sa demande validée");
        Exiger(DivergencesBeneficiaires.Comparable("D'Évrard-Noël œ_1") == "d evrard noel  _1", "noms comparés comme RIG v2");

        await DibeAsync(cn, commune, greffe, (id, siren, nature, nom, prenoms, n, version) => Message(id, siren, nature, nom, prenoms, n, version), Exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Divergences réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await DivergencesReellesAsync(cn, edi, commune, greffe, nombre, exiger);
    }

    /// <summary>La déclaration DIBE d'Infogreffe, contre une doublure locale qui exige l'authentification Digest : <see cref="Declares"/> dit qui est déclaré, par SIREN.</summary>
    private sealed class DoublureDibe : IDisposable
    {
        private readonly HttpListener ecoute = new();
        public readonly Dictionary<string, (string Nom, string Usage, string Prenoms)[]> Declares = [];
        public bool EnPanne;
        public int Demandes, EnClair;
        public string Adresse { get; }

        public DoublureDibe()
        {
            for (var port = 21900; ; port++)
            {
                try { ecoute.Prefixes.Clear(); ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}/racine/rbe"; break; }
                catch (HttpListenerException) when (port < 22000) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { } } });
        }

        private void Repondre(HttpListenerContext c)
        {
            void Rendre(int code, string corps) { c.Response.StatusCode = code; c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(corps)); c.Response.Close(); }
            static string Md5(string t) => Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(t)));
            if (c.Request.Headers["Authorization"] is not { } donne || !donne.StartsWith("Digest ", StringComparison.Ordinal))
            {
                if (c.Request.Headers["Authorization"] is not null) EnClair++;
                c.Response.AddHeader("WWW-Authenticate", "Digest realm=\"essai\", nonce=\"abc\", qop=\"auth\"");
                Rendre(401, "{}");
                return;
            }
            var champs = Regex.Matches(donne, "(\\w+)=\"?([^\",]*)\"?").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            if (champs["response"] != Md5($"{Md5("compte:essai:secret")}:abc:{champs["nc"]}:{champs["cnonce"]}:auth:{Md5("GET:" + champs["uri"])}")) { Rendre(403, "{}"); return; }
            Demandes++;
            if (EnPanne) { Rendre(503, "{}"); return; }
            if (!Declares.TryGetValue(c.Request.QueryString["siren"]!, out var personnes)) { Rendre(404, "{}"); return; }
            Rendre(200, JsonSerializer.Serialize(new { siren = c.Request.QueryString["siren"], beneficiaires = personnes.Select(p => new { nom_patronymique = p.Nom, nom_marital = p.Usage, prenoms = p.Prenoms }) }));
        }

        public DeclarationsDibe Ouvrir() => DeclarationsDibe.Ouvrir(Reglages((DeclarationsDibe.CleAdresse, Adresse), (DeclarationsDibe.CleIdentifiant, "compte"), (DeclarationsDibe.CleMotDePasse, "secret")))!;
        public static IConfiguration Reglages(params (string Cle, string Valeur)[] r) => new ConfigurationBuilder().AddInMemoryCollection(r.ToDictionary(x => x.Cle, x => (string?)x.Valeur)).Build();
        public void Dispose() => ecoute.Close();
    }

    private static async Task DibeAsync(string cn, SqlConnection commune, SqlConnection greffe, Func<int, string, string, string?, string?, int, string?, object> message, Action<bool, string> exiger)
    {
        static bool Refuse(params (string, string)[] r) { try { DeclarationsDibe.Ouvrir(DoublureDibe.Reglages(r)); return false; } catch (InvalidOperationException) { return true; } }
        exiger(DeclarationsDibe.Ouvrir(DoublureDibe.Reglages()) is null && Refuse((DeclarationsDibe.CleAdresse, "https://example.org/rbe")) && Refuse((DeclarationsDibe.CleAdresse, "http://example.org/rbe"), (DeclarationsDibe.CleIdentifiant, "a"), (DeclarationsDibe.CleMotDePasse, "b")),
            "déclaration DIBE : éteinte par défaut ; une adresse sans compte, ou en clair, est refusée au démarrage");
        await Jouer(cn, """
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES (4, 3, 'B1', '2018B00004', '444444444', '20180101', 'X', GETDATE(), '1');
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (4, 3);
            SET IDENTITY_INSERT rcs.Depot ON; INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (904, '2018N00004', '20181217', 'N'); SET IDENTITY_INSERT rcs.Depot OFF;
            INSERT INTO rcs.ActeDepose (IdDepot, Ordre, TypeActe, Description) VALUES (904, 1, 'BEN', '');
            INSERT INTO rcs.Action (IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES (4, 904, 'DAS', '2');
            """);
        using var doublure = new DoublureDibe();
        doublure.Declares["444444444"] = [("ROUX", "ROSSI", "Clémence")];
        using var declarations = doublure.Ouvrir();
        async Task<(string Erreurs, string Codes)> Recevoir(int id, string siren, string nature, string? nom, string? prenoms)
        {
            await DivergencesBeneficiaires.RecevoirAsync(commune, Greffe, $"BEDIV_3801_{id}.zip", ZipDivergence(Json(message(id, siren, nature, nom, prenoms, 0, "2.0"))), null, default);
            var erreurs = await DivergencesBeneficiaires.IntegrerAsync(commune, greffe, Greffe, new DistributeurNumeros(), default, declarations: declarations);
            var codes = await Lignes(cn, $"SELECT r.CodeRapport c FROM rcs.DivergenceRapport r JOIN rcs.DivergenceDetail t ON t.Id = r.IdDivergenceDetail JOIN jeu.DivergenceRecueV2 m ON m.DIVDMT_ID_DIVER = t.IdDivergence WHERE m.DIVDMT_NUM_DIV = '{id}' AND r.CodeRapport <> 5 ORDER BY r.Id");
            return (string.Join(" ", erreurs), string.Join(",", codes.Select(l => l["c"])));
        }
        var absent = await Recevoir(40, "444444444", "1", "Rossi", "clemence");
        var trouve = await Recevoir(41, "444444444", "2", "ROSSI", "Clemence");
        var inconnu = await Recevoir(42, "444444444", "2", "AUTRE", "Paul");
        exiger(absent == ("", "7") && trouve == ("", "3,9") && inconnu == ("", "3") && doublure is { Demandes: 3, EnClair: 0 }, $"déclaration DIBE : la personne signalée absente y est (7), introuvable au dossier mais déclarée là-bas (3 et 9), inconnue des deux (3) : {absent} {trouve} {inconnu}");
        var sans = await Recevoir(43, "333333333", "2", "ROSSI", "Clemence");
        exiger(sans == ("", "3") && doublure.Demandes == 3, "jumeau : un dossier sans déclaration déposée n'appelle pas Infogreffe");
        doublure.EnPanne = true;
        var panne = await Recevoir(44, "444444444", "2", "ROSSI", "Clemence");
        exiger(panne.Codes == "3" && panne.Erreurs.Contains("sans le contrôle") && !panne.Erreurs.Contains("ROSSI"), "déclaration DIBE injoignable : le signalement est reçu quand même, et le journal le dit " + panne.Erreurs);
    }

    private static async Task DivergencesReellesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, int nombre, Action<bool, string> exiger)
    {
        sourceRegent = RigDev;
        await StructureV2Async(cn, TablesInscriptions);
        await Jouer(cn, "DELETE FROM rcs.DivergenceRapport; DELETE FROM rcs.DivergenceDetail; DELETE FROM doc.Piece; DELETE FROM rcs.Divergence; DELETE FROM rcs.BeneficiaireEffectif; DELETE FROM rcs.TypeDivergence; DELETE FROM rcs.MotifDivergence;");
        await VerserAsync(cn, "rcs.TypeDivergence", "SELECT DIVREF_CODE_REFERENCE Code, DIVREF_LIBELLE Libelle, DIVREF_SYNONYME LibelleAbrege, DIVREF_NUM_ORDRE Ordre, DIVREF_ID_INFOGREFFE CodeInfogreffe FROM dbo.DIVERGENCE_REFERENCE");
        await Jouer(cn, "INSERT INTO rcs.MotifDivergence (Code, Libelle) VALUES ('DPABSBE', 'Déjà portée')");
        var messages = await Lignes(RigDev, $"""
            SELECT TOP ({nombre}) m.DIVDMT_NUM_DIV numero, m.DIVDMT_JSON x, m.DIVDMT_DATE_RECEP recu, v.*, t.DIVDET_ID_DIVDET detail, t.DIVDET_ID_BENEF benef, t.DIVDET_IDENTIFICATION_BENEF signale, r.DIVREF_CODE_REFERENCE nature, q.DMND_NOM nomDemande, q.DMND_NUM_INDICATIF gestion, q.DMND_CODE_PROSS processus, a.ACTRC_CODE_PROSS processusAction
            FROM dbo.DIVERGENCE_DEMAT m JOIN dbo.DIVERGENCE v ON v.DIVER_ID_DIVER = m.DIVDMT_ID_DIVER JOIN dbo.DIVERGENCE_DETAIL t ON t.DIVDET_ID_DIVER = v.DIVER_ID_DIVER JOIN dbo.DIVERGENCE_REFERENCE r ON r.DIVREF_ID_DIVREF = t.DIVDET_ID_DIVREF
            LEFT JOIN dbo.DEMANDE q ON q.DMND_ID_DMND = v.DIVER_ID_DMND LEFT JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = v.DIVER_ID_ACTRC ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', v.DIVER_ID_DIVER))
            """);
        var flux = (await Lignes(EdiDev, "SELECT FLUENT_RIG_ID i, FLUENT_REFERENCE r FROM dbo.FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'BE_DIVERGENCE' AND FLUENT_CODE_GREFFE = '3801' AND FLUENT_ETAT = 2 AND FLUENT_RIG_ID IS NOT NULL")).GroupBy(l => Convert.ToInt32(l["i"])).ToDictionary(g => g.Key, g => (string)g.Last()["r"]!);
        var (egales, references) = (0, 0);
        // Ce qu'Infogreffe a répondu ce jour-là ne se redemande pas : la doublure déclare les personnes que le rapport de RIG v2 dit y avoir trouvées (codes 7 et 9).
        using var infogreffe = new DoublureDibe();
        using var declarations = infogreffe.Ouvrir();
        var dibe = 0;
        foreach (var m in messages)
        {
            var (divergence, dossier, numero, le) = ((int)m["DIVER_ID_DIVER"]!, (int)m["DIVER_ID_DSRCS"]!, m["numero"]!.ToString()!, (DateTime)m["DIVER_DATE_CREATION"]!);
            var rapportV2 = await Lignes(RigDev, $"SELECT RTRIM(DIVLRA_TYPE) t, DIVLRA_CODE c, DIVLRA_DESCRIPTION d FROM dbo.DIVERGENCE_LIGNE_RAPPORT WHERE DIVLRA_ID_DIVER = {divergence} ORDER BY DIVLRA_ID_DIVLRA");
            foreach (var l in rapportV2) l["d"] = Tournure((string)l["d"]!);
            await ChargerDivergenceAsync(cn, dossier, divergence, le, rapportV2.Where(l => l["c"] is 5).Select(l => (string)l["d"]!).FirstOrDefault() ?? "");
            infogreffe.Declares.Clear();
            if (rapportV2.Any(l => l["c"] is 7 or 9))
            {
                using var json = JsonDocument.Parse((string)m["x"]!);
                infogreffe.Declares[json.RootElement.GetProperty("siren").GetString()!] = [(json.RootElement.GetProperty("beneficiaryName").GetString()!, "", json.RootElement.GetProperty("beneficiaryFirstname").GetString()!)];
                dibe++;
            }
            await Jouer(edi, "DELETE FROM edi.PieceJointeEntrant; DELETE FROM edi.FluxEntrant; DELETE FROM edi.FichierEntrant;");
            var pieces = await Lignes(RigDev, $"SELECT RTRIM(DIVPJ_TYPE_PJ) t, DIVPJ_NOM_FICHIER n FROM dbo.DIVERGENCE_PJ WHERE DIVPJ_ID_DIVER = {divergence} AND DIVPJ_IS_DEMAT = 1 AND DIVPJ_TYPE_PJ IN ('Synthese', 'Justif') ORDER BY DIVPJ_NUM_ORDRE");
            var zip = ZipDivergence(Encoding.UTF8.GetBytes((string)m["x"]!), [.. pieces.Where(p => (string)p["t"]! == "Justif").Select(p => ((string)p["n"]!, Pdf("j")))]);
            var recu = await DivergencesBeneficiaires.RecevoirAsync(commune, Greffe, $"BEDIV_{Greffe}_{numero}.zip", zip, null, default);
            var erreurs = recu.Erreur is { } e ? [e] : await DivergencesBeneficiaires.IntegrerAsync(commune, greffe, Greffe, new DistributeurNumeros(), default, () => le, declarations);
            var ecarts = new List<string>();
            if (erreurs.Count > 0) ecarts.Add("refusée : " + erreurs[0]);
            else
            {
                var id = (int)(await Scalaire(cn, "SELECT DIVDMT_ID_DIVER FROM jeu.DivergenceRecueV2 WHERE DIVDMT_NUM_DIV = '" + numero.Replace("'", "''") + "'"))!;
                var v3 = (await Lignes(cn, $"SELECT d.*, t.IdBeneficiaireEffectif, t.NomSignale, t.TypeDivergence, q.DMND_NOM, q.DMND_NUM_INDICATIF, q.DMND_CODE_PROSS, a.CodeProcessus FROM rcs.Divergence d JOIN rcs.DivergenceDetail t ON t.IdDivergence = d.Id JOIN jeu.DemandeV2 q ON q.DMND_ID_DMND = d.IdDemande JOIN rcs.Action a ON a.Id = d.IdAction WHERE d.Id = {id}")).Single();
                // Un bénéficiaire « non trouvé » (IsTrouve=0) mais rattaché l'a été ensuite par un agent : RIG v2 l'écrit vide à la réception.
                foreach (var (colonne, attendu) in new[] { ("IdDossier", m["DIVER_ID_DSRCS"]), ("Demandeur", m["DIVER_DEMANDEUR"]), ("SirenDemandeur", m["DIVER_DEMANDEUR_SIREN"]), ("CourrielDemandeur", m["DIVER_DEMANDEUR_EMAIL"]), ("Description", m["DIVER_DEMANDEUR_DESCRIPTION"]),
                    ("Origine", m["DIVER_ORIGINE"]), ("Emetteur", m["DIVER_EMETTEUR"]), ("TypeDivergence", m["nature"]), ("IdBeneficiaireEffectif", ((string)m["signale"]!).Contains("IsTrouve=1") ? m["benef"] : null), ("NomSignale", m["signale"]), ("DMND_NOM", m["nomDemande"]), ("DMND_NUM_INDICATIF", m["gestion"]), ("DMND_CODE_PROSS", m["processus"]), ("CodeProcessus", m["processusAction"]) })
                    if (Ansi(v3[colonne]?.ToString() ?? "") != (attendu?.ToString() ?? "").Trim()) ecarts.Add($"{colonne} : {PremierEcart(attendu?.ToString() ?? "", v3[colonne]?.ToString() ?? "")}");
                var rapport = await Lignes(cn, $"SELECT r.TypeRapport t, r.CodeRapport c, r.Description d FROM rcs.DivergenceRapport r JOIN rcs.DivergenceDetail t ON t.Id = r.IdDivergenceDetail WHERE t.IdDivergence = {id} ORDER BY r.Id");
                if (!rapport.Select(l => $"{l["t"]} {l["c"]} {l["d"]}").SequenceEqual(rapportV2.Select(l => $"{l["t"]} {l["c"]} {l["d"]}")))
                    ecarts.Add($"rapport : codes {string.Join(",", rapportV2.Select(l => l["c"]))} → {string.Join(",", rapport.Select(l => l["c"]))}{(rapportV2.Select(l => $"{l["c"]}").SequenceEqual(rapport.Select(l => $"{l["c"]}")) ? " (texte) : " + PremierEcart(string.Join("|", rapportV2.Select(l => l["d"])), string.Join("|", rapport.Select(l => l["d"]))) : "")}");
                var rangees = await Lignes(cn, $"SELECT TypePiece t, NomFichier n FROM doc.Piece WHERE IdDivergence = {id} ORDER BY Ordre");
                if (!rangees.Select(l => $"{l["t"]} {l["n"]}").SequenceEqual(pieces.Select(l => $"{l["t"]} {l["n"]}"))) ecarts.Add($"pièces : {pieces.Count} → {rangees.Count}");
                if (flux.TryGetValue(divergence, out var reference))
                {
                    static string Sans(string r) => Regex.Replace(r, "Demande=[^;]*", "Demande=");
                    var obtenue = (string)(await Scalaire(edi, "SELECT Reference FROM edi.FluxEntrant"))!;
                    if (Sans(obtenue) == Sans(reference)) references++; else ecarts.Add($"référence : « {Sans(reference)} » → « {Sans(obtenue)} »");
                }
            }
            if (ecarts.Count == 0) egales++;
            else Console.WriteLine($"  écart signalement {numero} du {le:dd/MM/yyyy} : {string.Join(" ; ", ecarts)}");
        }
        exiger(messages.Count > 0 && egales >= 0.9 * messages.Count, $"divergences des bénéficiaires, tous les signalements gardés par RIG v2 : {egales}/{messages.Count} identiques (divergence, point contesté, rapport, demande, pièces) ; {references} références de flux identiques sur {flux.Count(f => messages.Any(m => (int)m["DIVER_ID_DIVER"]! == f.Key))} ; {dibe} contrôles à la déclaration DIBE");
    }

    // La base de RIG v2 est en page 1252 : une puce de Word y est devenue « ? » ; la V3 la garde.
    private static string Ansi(string texte) => FluxSortants.Ansi.GetString(FluxSortants.Ansi.GetBytes(texte)).Trim();

    /// <summary>Le 09/02/2026, RIG v2 a changé la tournure de deux phrases du rapport (143 et 12 lignes antérieures dans RIG_DEV) : l'ancienne, dite comme la nouvelle, celle de la V3.</summary>
    private static string Tournure(string texte) => texte.Replace(" qui n'a pas pu être trouvé sur le dossier.", ".\r\nCependant ce bénéficiaire n'a pas pu être trouvé sur le dossier.")
        .Replace(" pour un dossier qui n'a pas de déclaration de bénéficiaire effectif et sur lequel cette divergence a déjà été signalée et est en attente de la société.",
            " pour un dossier pour lequel :\r\n- il n'y a pas de déclaration de bénéficiaire effectif\r\n- cette divergence a déjà été signalée et est en attente de la société.");

    /// <summary>Le premier endroit où deux textes diffèrent, en codes de caractères (un texte libre peut nommer quelqu'un).</summary>
    private static string PremierEcart(string a, string b)
    {
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        static string Vers(string t, int i) => string.Join(" ", t.Skip(i).Take(6).Select(c => char.IsLetter(c) ? c.ToString() : $"U+{(int)c:X4}"));
        return $"caractère {i} sur {a.Length}/{b.Length} : {Vers(a, i)} → {Vers(b, i)}";
    }

    /// <summary>Le dossier le jour du signalement : ses bénéficiaires d'alors, ses dépôts, ses signalements antérieurs. L'état d'un signalement antérieur ce jour-là est celui que le rapport de RIG v2 cite.</summary>
    private static async Task ChargerDivergenceAsync(string cn, int dossier, int divergence, DateTime le, string cites)
    {
        var jour = $"'{le:yyyyMMdd HH:mm:ss}'";
        await Jouer(cn, "DELETE FROM rcs.DivergenceRapport; DELETE FROM rcs.DivergenceDetail; DELETE FROM doc.Piece; DELETE FROM jeu.DivergenceRecueV2; DELETE FROM v2.GED_RIG; DELETE FROM rcs.Divergence; DELETE FROM rcs.BeneficiaireEffectif; DELETE FROM rcs.ActeDepose; DELETE FROM rcs.Depot; DELETE FROM jeu.AffaireV2; DELETE FROM jeu.ArriveeV2;");
        var siren = (await Lignes(RigDev, $"SELECT DSSRC_SIREN s FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = {dossier}"))[0]["s"];
        var dossiers = await Lignes(RigDev, $"SELECT 0 id, 0 action_, 0 passage, DSSRC_ID_DSRCS dossier FROM dbo.DOSSIER_RCS WHERE DSSRC_SIREN = '{siren}'");
        await DossiersRegentAsync(cn, dossiers);
        await Jouer(cn, "DELETE FROM jeu.DemandeV2");
        // Un bénéficiaire n'a pas de date de création : ses numéros se suivent, le plus grand déjà touché ce jour-là borne ceux qui existaient.
        await VerserAsync(cn, "rcs.Identite", $"SELECT -BENEF_ID_BENEF Id, -BENEF_ID_BENEF IdPersonne, BENEF_PATRONYME Patronyme, BENEF_NOM_USAGE NomUsage, BENEF_PRENOM_ETAT_CIVIL Prenoms FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_DSRCS = {dossier} AND BENEF_ID_BENEF <= (SELECT MAX(BENEF_ID_BENEF) FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_DATE_MODIFICATION <= {jour})");
        await VerserAsync(cn, "rcs.BeneficiaireEffectif", $"SELECT BENEF_ID_BENEF Id, BENEF_ID_DSRCS IdDossier, -BENEF_ID_BENEF IdIdentite, CASE WHEN BENEF_DATE_MODIFICATION > {jour} THEN 0 ELSE BENEF_SUPPRIME END EstSupprime FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_DSRCS = {dossier} AND BENEF_ID_BENEF <= (SELECT MAX(BENEF_ID_BENEF) FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_DATE_MODIFICATION <= {jour})");
        await VerserAsync(cn, "rcs.Depot", $"SELECT DPTRC_ID_DPTRC Id, DPTRC_NUM_DEPOT NumeroDepot, DPTRC_DATE DateDepot, RTRIM(DPTRC_CATEGORIE_DEPOT) CategorieDepot FROM dbo.DEPOT_RCS WHERE DPTRC_DATE <= {jour} AND DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS = {dossier})");
        await VerserAsync(cn, "rcs.ActeDepose", $"SELECT ACTDP_ID_ACDPS Id, ACTDP_ID_DPTRC IdDepot, ACTDP_NUM_ORDRE Ordre, RTRIM(ACTDP_ABREGE_PIECE) TypeActe, ISNULL(ACTDP_DESCRIPTION, '') Description FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS = {dossier})");
        foreach (var l in await Lignes(RigDev, $"SELECT ACTRC_ID_ACTRC a, ACTRC_ID_DPTRC d FROM dbo.ACTION_RCS WHERE ACTRC_ID_DPTRC IS NOT NULL AND ACTRC_ID_DSRCS = {dossier}")) await Jouer(cn, $"UPDATE rcs.Action SET IdDepot = {l["d"]} WHERE Id = {l["a"]}");
        await VerserAsync(cn, "rcs.Divergence", $"SELECT DIVER_ID_DIVER Id, DIVER_ID_DSRCS IdDossier, DIVER_DEMANDEUR Demandeur, DIVER_DEMANDEUR_SIREN SirenDemandeur, DIVER_STATUS Statut, DIVER_ETAT_AVANCEMENT EtatAvancement, DIVER_DATE_CREATION CreeLe FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS = {dossier} AND DIVER_ID_DIVER < {divergence}");
        await VerserAsync(cn, "rcs.DivergenceDetail", $"SELECT DIVDET_ID_DIVDET Id, DIVDET_ID_DIVER IdDivergence, DIVDET_ID_BENEF IdBeneficiaireEffectif, DIVREF_CODE_REFERENCE TypeDivergence, DIVDET_IDENTIFICATION_BENEF NomSignale FROM dbo.DIVERGENCE_DETAIL JOIN dbo.DIVERGENCE_REFERENCE ON DIVREF_ID_DIVREF = DIVDET_ID_DIVREF JOIN dbo.DIVERGENCE ON DIVER_ID_DIVER = DIVDET_ID_DIVER WHERE DIVER_ID_DSRCS = {dossier} AND DIVDET_ID_DIVER < {divergence}");
        await CopierLignes(RigDev, cn, "dbo.DIVERGENCE_DEMAT", $"DIVDMT_ID_DIVER IN (SELECT DIVER_ID_DIVER FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS = {dossier} AND DIVER_ID_DIVER < {divergence})", "jeu.DivergenceRecueV2");
        foreach (Match c in Regex.Matches(cites, @"^- (\d\d/\d\d/\d{4}) - Demandeur : (.*?) - Signalement (non démat|n° (\S+)) - Statut Rig : (.*?) - Statut Infogreffe : (.*?)\r?$", RegexOptions.Multiline))
        {
            var statut = c.Groups[5].Value switch { "Réceptionné" => -1, "En attente de la société" => 0, "Traité" => 1, _ => 2 };
            var etat = c.Groups[6].Value switch { "Enregistré" => "Enregistre", "Accepté" => "Accepte", "Refusé" => "Refuse", "En réclamation" => "EnReclamation", _ => "Aucun" };
            var lequel = c.Groups[4].Success ? $"Id IN (SELECT DIVDMT_ID_DIVER FROM jeu.DivergenceRecueV2 WHERE DIVDMT_NUM_DIV = '{c.Groups[4].Value}')"
                : $"Id NOT IN (SELECT DIVDMT_ID_DIVER FROM jeu.DivergenceRecueV2) AND CONVERT(char(10), CreeLe, 103) = '{c.Groups[1].Value}'";
            await Jouer(cn, $"UPDATE rcs.Divergence SET Statut = {statut}, EtatAvancement = '{etat}' WHERE {lequel}");
        }
    }
}
