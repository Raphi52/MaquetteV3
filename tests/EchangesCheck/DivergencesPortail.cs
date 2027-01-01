using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;

// Le portail des divergences (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/DivergencesPortail.cs).
//   1. contre une doublure locale : pages, documents, pannes, accusé, réponse perdue, refus et leurs jumeaux ;
//   2. avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : les réponses que RIG v2 a gardées (204), refaites depuis la divergence : JSON à l'octet, référence, diligence et relance ouvertes.
internal static partial class BancDemat
{
    private sealed class DoublurePortail : IDisposable
    {
        private readonly HttpListener ecoute = new();
        public readonly SortedDictionary<int, JsonObject> Signalements = [];
        public readonly ConcurrentQueue<(int Id, JsonNode Corps)> Accuses = new();
        public readonly Dictionary<string, (string? Nom, byte[] Octets)> Documents = [];
        public int Pannes503;
        public bool AccuseSansReponse, AccuseEnPanne;
        public string? Refus;
        public string Adresse { get; }

        public DoublurePortail()
        {
            for (var port = 21700; ; port++)
            {
                try { ecoute.Prefixes.Clear(); ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}/racine"; break; }
                catch (HttpListenerException) when (port < 21800) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { } } });
        }

        private void Repondre(HttpListenerContext c)
        {
            void Rendre(int code, string corps) => RendreOctets(code, Encoding.UTF8.GetBytes(corps));
            void RendreOctets(int code, byte[] corps) { c.Response.StatusCode = code; c.Response.OutputStream.Write(corps); c.Response.Close(); }
            var chemin = c.Request.Url!.AbsolutePath;
            if (c.Request.Headers["X-Auth-Rbe-Token"] != "jeton-essai" || c.Request.Headers["Authorization"] is not null) { Rendre(401, "{}"); return; }
            if (Pannes503 > 0) { Pannes503--; Rendre(503, "{}"); return; }
            if (c.Request.HttpMethod == "PATCH")
            {
                using var lire = new StreamReader(c.Request.InputStream);
                var corps = JsonNode.Parse(lire.ReadToEnd().TrimStart('\uFEFF'))!;
                if (c.Request.ContentType?.StartsWith("application/merge-patch+json") != true) { Rendre(415, "{}"); return; }
                if (AccuseEnPanne) { AccuseEnPanne = false; Rendre(500, "{}"); return; }
                var id = int.Parse(chemin.Split('/')[^1].Replace(".json", ""));
                Accuses.Enqueue((id, corps));
                if (Refus is not null) { Rendre(422, "{\"detail\":\"" + Refus + "\"}"); return; }
                Signalements[id]["status"] = (int)corps["status"]!;
                if (AccuseSansReponse) { AccuseSansReponse = false; c.Response.Abort(); return; }
                Rendre(200, "{\"id\":" + id + "}");
                return;
            }
            if (chemin == "/racine/signalements.json")
            {
                var q = c.Request.QueryString;
                Rendre(200, new JsonArray([.. Signalements.Values.Where(s => (int)s["status"]! == int.Parse(q["status"]!) && (string)s["clerkCode"]! == q["clerkCode"]).Skip((int.Parse(q["page"]!) - 1) * 2).Take(2).Select(s => s.DeepClone())]).ToJsonString());
                return;
            }
            if (chemin.StartsWith("/racine/signalements/")) { Rendre(200, Signalements[int.Parse(chemin.Split('/')[^1].Replace(".json", ""))].ToJsonString()); return; }
            if (!Documents.TryGetValue(chemin, out var d)) { Rendre(404, "{}"); return; }
            if (d.Nom is not null) c.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{d.Nom}\"");
            RendreOctets(200, d.Octets);
        }

        public void Deposer(int id, string siren, params (string Url, string? Libelle)[] documents) => Signalements[id] = JsonNode.Parse(JsonSerializer.Serialize(new
        {
            id, transmitterSiren = "999999999", transmitter = "BANQUE D'ESSAI", siren, nature = "nature", codeNature = "2", description = "à vérifier", createdAt = "2026-01-12T10:11:12+01:00", clerkCode = Greffe,
            transmitterEmail = "essai@example.org", beneficiaryName = "A", beneficiaryFirstname = "B", status = 0, documents = documents.Select(d => new { url = d.Url, libelle = d.Libelle }).ToArray(), denomination = "ESSAI", version = "2.0"
        }))!.AsObject();

        public void Dispose() => ecoute.Close();
    }

    public static async Task PortailAsync(string racine, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("PortailEdi");
        await using var greffe = await BaseJetable.CreerAsync("PortailGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        await StructureV2Async(cn, [.. TablesInscriptions, "DIVERGENCE_DEMAT", "DEMANDE_EDITION", "PARAMETRE_EDITION", "GED_RIG", "AFFAIRE", "ARRIVEE"]);
        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "rcs.EvenementRegistre", "rcs.InscriptionRegistre", "rcs.Depot", "rcs.ActeDepose", "rcs.BeneficiaireEffectif",
            "rcs.Divergence", "rcs.DivergenceDetail", "rcs.Diligence", "rcs.Relance", "ref.InformationGreffe" }.Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await Jouer(cn, $"INSERT INTO ref.InformationGreffe (CodeGreffe) VALUES ('{Greffe}')");
        await using var baseGreffe = new SqlConnection(cn);
        await baseGreffe.OpenAsync();
        await using var baseCommune = new SqlConnection(edi);
        await baseCommune.OpenAsync();
        await PortailFabriqueAsync(cn, edi, baseGreffe, baseCommune, (ok, quoi) => exiger(ok, "portail des divergences, " + quoi));
        if (reelles) await ReponsesPortailReellesAsync(cn, edi, baseGreffe, baseCommune, exiger);
    }

    private static async Task PortailFabriqueAsync(string cn, string edi, SqlConnection greffe, SqlConnection commune, Action<bool, string> exiger)
    {
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        using var doublure = new DoublurePortail();
        IConfiguration Reglages(params (string Cle, string? Valeur)[] plus) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [DivergencesPortail.CleAdresse] = doublure.Adresse, [DivergencesPortail.CleSignalements] = "signalements", [DivergencesPortail.CleAccuse] = "accuses", [DivergencesPortail.CleSuffixe] = ".json",
            [DivergencesPortail.CleJeton(Greffe)] = "jeton-essai", [DivergencesPortail.CleAttente] = "0"
        }.Concat(plus.Select(p => KeyValuePair.Create(p.Cle, p.Valeur))).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Last().Value)).Build();
        DivergencesPortail Ouvrir(IConfiguration c) => new(null!, new BaseRig(edi), null!, new(), c);
        static bool Refuse(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
        var vide = new ConfigurationBuilder().Build();
        IConfiguration Seules(params string[] cles) => new ConfigurationBuilder().AddInMemoryCollection(cles.ToDictionary(c => c, c => (string?)(c == DivergencesPortail.CleGreffes ? Greffe : "oui"))).Build();
        exiger(!Ouvrir(vide).EstActif(Greffe) && !Ouvrir(Seules(DivergencesPortail.CleLire, DivergencesPortail.CleRepondre)).EstActif(Greffe) && Ouvrir(Seules(DivergencesPortail.CleGreffes)).EstActif(Greffe)
            && Refuse(() => Ouvrir(Seules(DivergencesPortail.CleGreffes, DivergencesPortail.CleLire))) && Refuse(() => DivergencesPortail.Portail.Ouvrir(Reglages((DivergencesPortail.CleAdresse, "http://example.org/x")), Greffe))
            && Refuse(() => DivergencesPortail.Portail.Ouvrir(Reglages((DivergencesPortail.CleJeton(Greffe), null)), Greffe)), "éteint par défaut ; lire sans adresse est refusé au démarrage, une adresse en clair ou un greffe sans jeton aussi");

        // LIRE : trois pages (cinq signalements, deux par page).
        var portail = DivergencesPortail.Portail.Ouvrir(Reglages(), Greffe);
        Task<IReadOnlyList<string>> Lire() => DivergencesPortail.LireAsync(commune, portail, Greffe, default);
        doublure.Deposer(1, "111111111", ("/api/documents/1", "Pièce d'identité / copie"), ("/api/documents/2", null));
        (doublure.Documents["/racine/documents/1"], doublure.Documents["/racine/documents/2"]) = (("x.pdf", Pdf("un")), ("photo.PNG", [1, 2, 3]));
        doublure.Deposer(2, "111111111");
        doublure.Deposer(3, "");
        doublure.Deposer(4, "111111111", ("/api/documents/4", null));
        doublure.Documents["/racine/documents/4"] = ("programme.exe", [1]);
        doublure.Deposer(5, "111111111", ("https://ailleurs.example/x.pdf", null));
        doublure.Deposer(6, "111111111");
        doublure.Signalements[6]["clerkCode"] = "6901";
        doublure.Pannes503 = 2;
        var erreurs = await Lire();
        int Etat(int id) => (int)doublure.Signalements[id]["status"]!;
        exiger(erreurs.Count == 3 && Etat(1) == 1 && Etat(2) == 1 && Etat(6) == 0 && await N(edi, "edi.FluxEntrant WHERE CodeEdi = 'BE_DIVERGENCE' AND Etat = 1") == 2, "cinq signalements sur trois pages, malgré deux pannes : deux reçus et accusés ; celui d'un autre greffe reste");
        exiger(Etat(3) == 2 && erreurs[0].Contains("siren") && Etat(4) == 2 && erreurs[1].Contains("extension") && Etat(5) == 2 && erreurs[2].Contains("adresse") && doublure.Accuses.First(a => a.Id == 3).Corps["statusCommentaire"]!.ToString().Contains("siren"),
            "sans SIREN, document d'un autre type, document hors du portail : accusés en erreur, avec le motif");
        exiger((await Lignes(edi, "SELECT p.Nom n FROM edi.PieceJointeEntrant p WHERE p.Reference = 'PJ' ORDER BY p.Id")).Select(l => (string)l["n"]!).SequenceEqual(["1_Piece d'identite _ copie.pdf", "2_photo.PNG"]), "les documents gardent le nom que RIG v2 leur donne");
        var nombre = doublure.Accuses.Count;
        exiger((await Lire()).Count == 0 && doublure.Accuses.Count == nombre, "un second passage ne reçoit ni n'accuse plus rien");
        doublure.Deposer(7, "111111111");
        doublure.AccuseSansReponse = true;
        exiger((await Lire()).Single().Contains("prochain passage") && (await Lire()).Count == 0 && doublure.Accuses.Count(a => a.Id == 7) == 1, "réponse de l'accusé perdue : le portail l'a, il n'est pas accusé deux fois");
        doublure.Deposer(8, "111111111");
        doublure.AccuseEnPanne = true;
        exiger((await Lire()).Count == 1 && Etat(8) == 0 && (await Lire()).Count == 0 && Etat(8) == 1 && await N(edi, "edi.FichierEntrant WHERE Nom = 'BEDIV_3801_8.zip'") == 1, "jumeau : le portail ne l'a pas, il est accusé au passage suivant sans être reçu deux fois");
        doublure.Deposer(9, "111111111", ("/api/documents/9", null));
        doublure.Documents["/racine/documents/9"] = ("x.pdf", Pdf("neuf"));
        doublure.Pannes503 = 1000;
        exiger((await Lire()).Single().Contains("ne répond pas") && Etat(9) == 0, "portail en panne : rien d'accusé en erreur");
        doublure.Pannes503 = 0;
        exiger((await Lire()).Count == 0 && Etat(9) == 1, "jumeau : revenu, il est reçu");

        // PRÉPARER.
        await Jouer(cn, """
            INSERT INTO rcs.TypeDivergence (Code, Libelle) VALUES ('BE_DIV_ABS', 'x'), ('BE_DIV_NOM', 'x');
            INSERT INTO rcs.MotifDivergence (Code, Libelle, CodeInfogreffe) VALUES ('NF', 'x', '33'), ('SANS', 'x', NULL);
            INSERT INTO rcs.ReglageDiligence (Niveau, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur) SELECT 'Nature', v.n, 'RSURV', 1, 'DelaiRelance', 'Mois=3' FROM (VALUES ('SDIVBE47'), ('SDIVBE47-1')) v(n) WHERE EXISTS (SELECT 1 FROM rcs.NatureDiligence x WHERE x.Code = v.n);
            SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, Denomination) VALUES (1, 1, 'ESSAI SAS'); SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES (1, 1, 'B1', '2020B00001', '111111111', '20200101', 'X', GETDATE(), '1');
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (1, 1);
            INSERT INTO jeu.DemandeV2 (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_CODE_PROSS) VALUES (50, 'D2600100001', 'DBEN');
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_CODE_MAQUETTE) VALUES ('LOT2_REGUL_BE_47_1', 'REGUL_BE_47_1'), ('LOT2_REL_DIVBE_47', 'SURV_REL_DIVBE_47');
            """);
        async Task Poser(int id, string etat, string? motif, string type, int sansCourrier = 0, int statut = 0, string? lettre = null) => await Jouer(cn, $"""
            SET IDENTITY_INSERT rcs.Divergence ON;
            INSERT INTO rcs.Divergence (Id, IdDossier, IdAction, IdDemande, Statut, EstSansCourrier, Origine, MotifDivergence, CommentaireMotif, EtatTraitement, EtatAvancement) VALUES ({id}, 1, 9, 50, {statut}, {sansCourrier}, 'Signalement', {(motif is null ? "NULL" : $"'{motif}'")}, N'Déjà / fait', 'AEnvoyer', '{etat}');
            SET IDENTITY_INSERT rcs.Divergence OFF;
            INSERT INTO rcs.DivergenceDetail (IdDivergence, TypeDivergence) VALUES ({id}, '{type}');
            INSERT INTO jeu.DivergenceRecueV2 (DIVDMT_ID_DIVDMT, DIVDMT_ID_DIVER, DIVDMT_NUM_DIV) VALUES ({id}, {id}, '{id}');
            DELETE FROM v2.DEMANDE_EDITION;
            {(lettre is null ? "" : $"INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMND, DMNED_CODE_MAQUETTE) VALUES (50, '{lettre}');")}
            """);
        var le = new DateTime(2026, 1, 12, 18, 30, 0);
        Task<IReadOnlyList<string>> Preparer() => DivergencesPortail.PreparerAsync(greffe, commune, Greffe, () => le, null, default);
        async Task<string> Corps(int id) => Encoding.UTF8.GetString((byte[])(await Scalaire(edi, $"SELECT TOP (1) Flux FROM edi.FluxSortant WHERE RigId = {id} ORDER BY Id DESC"))!);
        await Jouer(edi, "DELETE FROM edi.PieceJointeEntrant; DELETE FROM edi.FluxEntrant; DELETE FROM edi.FichierEntrant;");
        await Poser(1, "Refuse", "NF", "BE_DIV_NOM");
        exiger((await Preparer()).Count == 0 && await Corps(1) == "\uFEFF{\n    \"status\": 3,\n    \"statusCodeMotif\": 33,\n    \"statusCommentaire\": \"Déjà \\/ fait\",\n    \"statusLabel\": null\n}" && await N(cn, "rcs.Diligence") == 0
            && await N(edi, "edi.FichierSortant WHERE Nom = 'BEDIV_3801_1_Rejete' AND IdfCft = 'Rejete'") == 1 && await N(cn, "rcs.Divergence WHERE EtatTraitement = 'Envoye' AND DateTraitement = '2026-01-12T18:30:00'") == 1, "un refus et son motif, l'écriture de RIG v2 ; aucune relance");
        foreach (var (id, motif) in new[] { (2, (string?)null), (3, "SANS") }) await Poser(id, "Refuse", motif, "BE_DIV_NOM");
        exiger((await Preparer()).Count == 2 && await N(edi, "edi.FichierSortant") == 1 && await N(cn, "rcs.Divergence WHERE EtatTraitement = 'AEnvoyer'") == 2, "jumeaux : un refus sans motif, ou dont le motif n'a pas de code au portail, est dit et attend");
        await Jouer(cn, "DELETE FROM jeu.DivergenceRecueV2 WHERE DIVDMT_ID_DIVER IN (2, 3)");
        await Poser(4, "Accepte", null, "BE_DIV_NOM", lettre: "REGUL_BE_47_1");
        await Preparer();
        exiger(await N(cn, "rcs.Diligence d JOIN rcs.Relance r ON r.IdDiligence = d.Id WHERE d.IdActionRcs = 9 AND d.NatureDiligence = 'SDIVBE47-1' AND d.EtatDiligence = '1' AND d.EtatRelance = '2' AND r.NumeroOrdre = 1 AND r.TypeRelance = 'A' AND r.Auteur = '3'") == 1, "acceptée : la diligence et sa première relance, par lettre");
        await Poser(5, "Accepte", null, "BE_DIV_ABS");
        await Preparer();
        exiger(await N(cn, "rcs.Diligence d JOIN rcs.Relance r ON r.IdDiligence = d.Id WHERE d.NatureDiligence = 'SDIVBE47' AND r.TypeRelance = 'S'") == 1, "une absence de bénéficiaire sur un dossier sans déclaration ouvre l'autre diligence, sans lettre");
        await Poser(6, "Accepte", null, "BE_DIV_NOM", sansCourrier: 1);
        await Poser(7, "Accepte", null, "BE_DIV_NOM", statut: 2);
        await Preparer();
        exiger(await N(cn, "rcs.Diligence") == 2 && await N(edi, "edi.FichierSortant") == 5, "sans courrier, ou déjà terminée : la réponse part, aucune relance");
        await Jouer(cn, "UPDATE rcs.Divergence SET EtatTraitement = 'AEnvoyer', DateTraitement = NULL WHERE Id = 7");
        await Preparer();
        exiger(await N(edi, "edi.FichierSortant") == 5, "coupure entre les deux bases : pas de seconde réponse");

        // RÉPONDRE.
        foreach (var id in new[] { 1, 4, 5, 6, 7 }) { doublure.Deposer(id, "111111111"); doublure.Signalements[id]["status"] = 1; }
        doublure.Accuses.Clear();
        Task<IReadOnlyList<string>> Repondre() => DivergencesPortail.RepondreAsync(commune, portail, Greffe, () => le, default);
        doublure.AccuseSansReponse = true;
        exiger((await Repondre()).Single().Contains("en suspens") && (await Repondre()).Count == 0 && doublure.Accuses.Count == 5 && Etat(1) == 3 && Etat(4) == 4 && Etat(7) == 4 && await N(edi, "edi.FichierSortant WHERE Etat = 3") == 5,
            "les cinq réponses partent chacune une fois, la première malgré sa réponse perdue");
        await Jouer(edi, "DELETE FROM edi.Transport; UPDATE edi.FichierSortant SET Etat = 1 WHERE Nom = 'BEDIV_3801_1_Rejete'");
        doublure.Accuses.Clear();
        doublure.Signalements[1]["status"] = 1;
        doublure.AccuseEnPanne = true;
        exiger((await Repondre()).Count == 1 && doublure.Accuses.IsEmpty && (await Repondre()).Count == 0 && doublure.Accuses.Count == 1, "jumeau : le portail ne l'a pas prise, elle repart");
        await Jouer(edi, "DELETE FROM edi.Transport; UPDATE edi.FichierSortant SET Etat = 1 WHERE Nom = 'BEDIV_3801_1_Rejete'");
        doublure.Refus = "motif inconnu";
        erreurs = await Repondre();
        doublure.Refus = null;
        exiger(erreurs.Single().Contains("422") && !erreurs[0].Contains("inconnu") && (await Repondre()).Count == 0 && await N(edi, "edi.FichierSortant WHERE Etat = 8 AND Erreur LIKE '%motif inconnu%'") == 1, "refusée par le portail : le fichier garde la raison et ne repart pas seul");
    }

    private static async Task ReponsesPortailReellesAsync(string cn, string edi, SqlConnection greffe, SqlConnection commune, Action<bool, string> exiger)
    {
        await Jouer(cn, "DELETE FROM rcs.Relance; DELETE FROM rcs.Diligence; DELETE FROM rcs.DivergenceDetail; DELETE FROM rcs.Divergence; DELETE FROM jeu.DivergenceRecueV2; DELETE FROM rcs.TypeDivergence; DELETE FROM rcs.MotifDivergence; DELETE FROM v2.PARAMETRE_EDITION; DELETE FROM jeu.DemandeV2;");
        await VerserAsync(cn, "rcs.TypeDivergence", "SELECT DIVREF_CODE_REFERENCE Code, DIVREF_LIBELLE Libelle, DIVREF_SYNONYME LibelleAbrege, DIVREF_NUM_ORDRE Ordre, DIVREF_ID_INFOGREFFE CodeInfogreffe FROM dbo.DIVERGENCE_REFERENCE");
        await VerserAsync(cn, "rcs.MotifDivergence", "SELECT RTRIM(DIVTM_VALEUR) Code, DIVTM_LIBELLE_ECRAN Libelle, DIVTM_CODE_INFOGREFFE CodeInfogreffe FROM dbo.DIVERGENCE_TYPE_MOTIF");
        await CopierLignes(RigDev, cn, "dbo.PARAMETRE_EDITION", "PRMED_CODE IN ('LOT2_REGUL_BE_47_1', 'LOT2_REL_DIVBE_47')", "v2.PARAMETRE_EDITION");
        var envois = await Lignes(EdiDev, "SELECT FLUSOR_RIG_ID i, FLUSOR_REFERENCE r, FLUSOR_DATE_CREATION le, FLUSOR_FLUX x FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'BE_DIVERGENCE' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_ETAT = 2");
        var (egales, relances, ouvertes) = (0, 0, 0);
        foreach (var e in envois)
        {
            var (id, le) = (Convert.ToInt32(e["i"]), (DateTime)e["le"]!);
            var ecarts = new List<string>();
            var v2 = (await Lignes(RigDev, $"SELECT DIVER_ID_DSRCS d, DIVER_ID_ACTRC a, DIVER_ID_DMND q, DIVER_CODE_MOTIF m, DIVER_COMMENTAIRES_MOTIF c, DIVER_ETAT_AVANCEMENT av, DIVER_SANS_COURRIER_REGUL s, DIVER_STATUS st, DIVER_DATE_MODIFICATION le FROM dbo.DIVERGENCE WHERE DIVER_ID_DIVER = {id}")).SingleOrDefault();
            if (v2 is null) { Console.WriteLine($"  écart divergence {id} : absente de RIG_DEV"); continue; }
            // Le dossier et la divergence le jour de l'envoi (« terminée » seulement si elle l'était déjà).
            await Jouer(cn, "DELETE FROM rcs.Relance; DELETE FROM rcs.Diligence;");
            await ChargerDivergenceAsync(cn, (int)v2["d"]!, id + 1, le, "");
            await CopierLignes(RigDev, cn, "dbo.DEMANDE", $"DMND_ID_DMND = {v2["q"]}", "jeu.DemandeV2");
            await Jouer(cn, "DELETE FROM v2.DEMANDE_EDITION");
            await CopierLignes(RigDev, cn, "dbo.DEMANDE_EDITION", $"DMNED_ID_DMND = {v2["q"]}", "v2.DEMANDE_EDITION");
            await using (var poser = new SqlCommand("UPDATE rcs.Divergence SET IdAction = @a, IdDemande = @q, MotifDivergence = @m, CommentaireMotif = @c, EtatAvancement = @av, EstSansCourrier = @s, Statut = @st, EtatTraitement = 'AEnvoyer', DateTraitement = NULL WHERE Id = @id", greffe))
            {
                foreach (var (nom, valeur) in new[] { ("@a", v2["a"]), ("@q", v2["q"]), ("@m", v2["m"]), ("@c", v2["c"]), ("@av", v2["av"]), ("@s", v2["s"]), ("@st", (int)Convert.ToInt32(v2["st"]) == 2 && (v2["le"] as DateTime? ?? le) > le ? 0 : v2["st"]), ("@id", id) })
                    poser.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
                await poser.ExecuteNonQueryAsync();
            }
            await Jouer(edi, "UPDATE edi.FluxSortant SET IdFichier = NULL; DELETE FROM edi.Transport; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant;");
            var erreurs = await DivergencesPortail.PreparerAsync(greffe, commune, Greffe, () => le, null, default);
            if (erreurs.Count > 0) ecarts.Add("refusée : " + erreurs[0]);
            else
            {
                var v3 = (await Lignes(edi, "SELECT Flux x, Reference r FROM edi.FluxSortant")).Single();
                if (!((byte[])v3["x"]!).AsSpan().SequenceEqual((byte[])e["x"]!)) ecarts.Add($"corps : « {Encoding.UTF8.GetString((byte[])e["x"]!).ReplaceLineEndings(" ")} » → « {Encoding.UTF8.GetString((byte[])v3["x"]!).ReplaceLineEndings(" ")} »");
                if ((string)v3["r"]! != (string)e["r"]!) ecarts.Add($"référence : « {e["r"]} » → « {v3["r"]} »");
                // La diligence et sa première relance. La date limite suit un réglage du greffe changé depuis (« Mois=3 », aujourd'hui « Jour=0 ») : non comparée.
                string Cle(Dictionary<string, object?>? l) => l is null ? "aucune" : string.Join(" ", l.Values.Select(x => x?.ToString()?.Trim()));
                var attendue = (await Lignes(RigDev, $"SELECT TOP (1) RTRIM(d.DLGRC_NATURE_DILIGENCE) n, RTRIM(d.DLGRC_MOTIF_DILIGENCE) m, RTRIM(d.DLGRC_ETAT_RELANCE) e, r.RLCRC_NUM_ORDRE o, RTRIM(r.RLCRC_AUTEUR) a, RTRIM(r.RLCRC_INTERVENANT) i, RTRIM(r.RLCRC_TYPE_RELANCE) t FROM dbo.DILIGENCE_RCS d JOIN dbo.RELANCE_RCS r ON r.RLCRC_ID_DLGRC = d.DLGRC_ID_DLGRC WHERE d.DLGRC_ID_ACTRC = {v2["a"]} AND r.RLCRC_NUM_ORDRE = 1 AND ABS(DATEDIFF(minute, r.RLCRC_DATE_RELANCE, '{le:yyyyMMdd HH:mm:ss}')) < 60")).SingleOrDefault();
                var obtenue = (await Lignes(cn, "SELECT TOP (1) d.NatureDiligence n, d.MotifDiligence m, d.EtatRelance e, r.NumeroOrdre o, r.Auteur a, r.Intervenant i, r.TypeRelance t FROM rcs.Diligence d JOIN rcs.Relance r ON r.IdDiligence = d.Id")).SingleOrDefault();
                if (attendue is not null) ouvertes++;
                if (attendue is not null) attendue["e"] = "2";   // la relance suivante l'avance
                if (Cle(attendue) == Cle(obtenue)) relances++; else ecarts.Add($"relance : {Cle(attendue)} → {Cle(obtenue)}");
            }
            if (ecarts.Count == 0) egales++; else Console.WriteLine($"  écart divergence {id} du {le:dd/MM/yyyy} : {string.Join(" ; ", ecarts)}");
        }
        exiger(envois.Count > 0 && egales >= 0.9 * envois.Count, $"portail des divergences, vraies réponses de RIG v2 : {egales}/{envois.Count} identiques (JSON à l'octet, référence, relance) ; {relances} relances comme RIG v2, dont {ouvertes} ouvertes");
    }
}
