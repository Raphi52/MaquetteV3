using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Supervision;

// LE CONNECTEUR DE L'API DE L'INPI contre une DOUBLURE LOCALE (lot 15 du plan-9ec7f16d) : « EchangesCheck --connecteur ». Un vrai serveur HTTP sur
// 127.0.0.1 joue l'INPI ; rien ne sort du poste. Puis, avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule), de VRAIES réponses de l'INPI gardées
// par RIG v2 (DMTLCF_JSON_FONCTIONNEL, JsonComplet des actes et des comptes) sont converties et comparées au XML qu'il en avait tiré.
internal static partial class BancDemat
{
    private sealed class DoublureInpi : IDisposable
    {
        private readonly HttpListener ecoute = new();
        public readonly ConcurrentQueue<string> Appels = new();
        public readonly ConcurrentQueue<JsonNode> Accuses = new();
        public readonly SortedDictionary<int, JsonObject> Depots = [];
        public readonly HashSet<int> PiecesEnPanne = [];
        public int Pannes503, Jeton = 1, JetonsRefuses;
        public bool AccuseSansReponse, AccusePerdu;
        public readonly ConcurrentQueue<(string Methode, string Chemin, string Corps)> Reponses = new();
        public string? RefusReponse;
        public string Adresse { get; }

        public DoublureInpi()
        {
            for (var port = 21500; ; port++)
            {
                try { ecoute.Prefixes.Clear(); ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}"; break; }
                catch (HttpListenerException) when (port < 21600) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { } } });
        }

        private void Repondre(HttpListenerContext c)
        {
            var (chemin, methode) = (c.Request.Url!.AbsolutePath, c.Request.HttpMethod);
            Appels.Enqueue(methode + " " + c.Request.Url.PathAndQuery);
            void Rendre(int code, byte[] corps) { c.Response.StatusCode = code; c.Response.OutputStream.Write(corps); c.Response.Close(); }
            void Json(object o) => Rendre(200, Encoding.UTF8.GetBytes(o is JsonNode n ? n.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) : o.ToString()!));
            if (chemin == "/connexion") { Json("{\"token\":\"jeton" + Jeton + "\"}"); return; }
            if (JetonsRefuses > 0) { JetonsRefuses--; Jeton++; Rendre(401, "{\"code\":401,\"message\":\"Expired JWT Token\"}"u8.ToArray()); return; }
            if (c.Request.Headers["Authorization"] != "Bearer jeton" + Jeton) { Rendre(401, "{}"u8.ToArray()); return; }
            if (Pannes503 > 0) { Pannes503--; Rendre(503, "{}"u8.ToArray()); return; }
            // Une validation ou un refus (PUT), une réclamation (POST) : InpiReponses.cs.
            if (methode == "PUT" || chemin is "/api/regularization_requests" or "/api/simplified_formalities")
            {
                using var lire = new StreamReader(c.Request.InputStream);
                var corps = lire.ReadToEnd();
                if (AccusePerdu) { AccusePerdu = false; Rendre(500, "{}"u8.ToArray()); return; }
                Reponses.Enqueue((methode, chemin, corps));
                if (RefusReponse is not null) { Rendre(400, Encoding.UTF8.GetBytes("{\"detail\":\"" + RefusReponse + "\"}")); return; }
                if (chemin != "/api/simplified_formalities") Depots[int.Parse(Regex.Match(chemin + corps, @"validation_requests\\?/(\d+)").Groups[1].Value)]["status"] = methode == "PUT" ? (string)JsonNode.Parse(corps)!["status"]! : "AMENDMENT_PENDING";
                if (AccuseSansReponse) { AccuseSansReponse = false; c.Response.Abort(); return; }
                Json("{}");
                return;
            }
            if (methode == "POST")
            {
                using var lire = new StreamReader(c.Request.InputStream);
                var corps = JsonNode.Parse(lire.ReadToEnd())!;
                if (AccusePerdu) { AccusePerdu = false; Rendre(500, "{}"u8.ToArray()); return; }
                Accuses.Enqueue(corps);
                var id = int.Parse(Regex.Match(corps.ToJsonString(), @"validation_requests/(\d+)").Groups[1].Value);
                (Depots[id]["new"], Depots[id]["lastAcknowledgeDate"]) = (false, DateTimeOffset.Now.ToString("o"));
                if (AccuseSansReponse) { AccuseSansReponse = false; c.Response.Abort(); return; }
                Json($"{{\"success\":[{id}],\"errors\":[]}}");
                return;
            }
            var m = Regex.Match(chemin, @"^/api/\w*validation_requests(?:/(\d+))?(.*)$");
            if (m.Groups[1].Value == "")
            {
                var q = c.Request.QueryString;
                var (page, taille) = (int.Parse(q["page"]!), int.Parse(q["itemsPerPage"]!));
                Json(new JsonArray([.. Depots.Values.Where(d => (bool)d["new"]! && (string)d["status"]! == q["status"] && (string)d["partnerCenter"]!["code"]! == q["partnerCenter.code"]).Skip((page - 1) * taille).Take(taille).Select(d => d.DeepClone())]));
                return;
            }
            var depot = int.Parse(m.Groups[1].Value);
            if (m.Groups[2].Value == "") { Json(Depots[depot]); return; }
            if (m.Groups[2].Value.EndsWith("/file")) { if (PiecesEnPanne.Contains(depot)) Rendre(503, []); else Rendre(200, Pdf("piece")); return; }
            Json(new JsonArray([.. new[] { "PJ_99", "PJ_95", "PJ_153" }.Select((t, i) => (JsonNode)new JsonObject { ["id"] = depot * 10 + i, ["size"] = 10, ["nomDocument"] = "Pièce n° " + i + ".pdf", ["typeDocument"] = t, ["documentExtension"] = "pdf", ["created"] = "2026-02-02T07:55:20+01:00" })]));
        }

        public void Deposer(int id, string? national = null) => Depots[id] = JsonNode.Parse($$$"""
            {"id":{{{id}}},"status":"VALIDATION_PENDING","new":true,"lastAcknowledgeDate":null,"partnerCenter":{"id":1,"code":"G3801"},"updated":"2026-02-02T07:57:56+01:00",
             "acteDeposit":{"id":{{{id + 1}}},"companyName":"L’ESSAI","referenceMandataire":"REF","siren":"123456789","numNat":"{{{national ?? "A" + id}}}","liasseNumber":"A{{{id}}}",
             "content":{"declarant":{"individu":{"descriptionPersonne":{"nom":"FICTIF","prenoms":["Paul"]} } } },"created":"2026-02-02T07:56:35+01:00","greffesCarts":{"total":919} } }
            """)!.AsObject();

        public void Dispose() => ecoute.Close();
    }

    public static async Task ConnecteurAsync(string racine, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("InpiApi");
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        var edi = commune.Connexion;
        var baseCommune = new BaseRig(edi);
        using var inpi = new DoublureInpi();
        var reglages = new Dictionary<string, string?>
        {
            [RecuperationInpi.CleGreffes] = Greffe, [RecuperationInpi.CleFlux] = DematActes.Code, [RecuperationInpi.CleAdresse] = inpi.Adresse, [RecuperationInpi.CleConnexion] = "/connexion",
            [RecuperationInpi.CleIdentifiant] = "essai", [RecuperationInpi.CleMotDePasse] = "essai", [RecuperationInpi.CleParPage] = "2", [RecuperationInpi.CleAttente] = "0",
            ["Echanges:InpiApi:INPI_DAS:CheminPieces"] = "/api/acte_deposit_validation_requests/{0}/pieces", ["Echanges:InpiApi:INPI_DAS:CheminAccuse"] = "/api/accuses_actes"
        };
        RecuperationInpi Ouvrir(params (string Cle, string? Valeur)[] autres)
        {
            var c = new Dictionary<string, string?>(reglages);
            foreach (var (cle, valeur) in autres) c[cle] = valeur;
            return new RecuperationInpi(baseCommune, new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(),
                new ConfigurationBuilder().AddInMemoryCollection(c).Build(), NullLogger<RecuperationInpi>.Instance, null);
        }
        async Task<int> N(string sql) => Convert.ToInt32(await Scalaire(edi, "SELECT COUNT(*) FROM " + sql));
        static bool Refuse(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }

        for (var i = 0; i < 5; i++) inpi.Deposer(8001 + i);
        var eteint = Ouvrir((RecuperationInpi.CleGreffes, null));
        exiger((await eteint.RecupererAsync(Greffe, default)).Count == 0 && !eteint.EstActif(Greffe) && inpi.Appels.IsEmpty, "connecteur : éteint par défaut, aucun appel");
        exiger(Refuse(() => Ouvrir((RecuperationInpi.CleAdresse, "http://inpi.example"))) && Refuse(() => Ouvrir((RecuperationInpi.CleMotDePasse, ""))) && Refuse(() => Ouvrir((RecuperationInpi.CleFlux, "INCONNU")))
            && Refuse(() => Ouvrir((RecuperationInpi.CleAccuser, "oui"), ("Echanges:InpiApi:INPI_DAS:CheminAccuse", null))) && !Refuse(() => Ouvrir((RecuperationInpi.CleAdresse, "https://inpi.example"))),
            "connecteur : adresse en clair, mot de passe, flux ou adresse d'accusé manquants refusés au démarrage ; jumeau https accepté");

        // Pagination, une panne passagère et un jeton périmé dans le même passage.
        (inpi.Pannes503, inpi.JetonsRefuses) = (2, 1);
        var lecture = Ouvrir();
        var erreurs = await lecture.RecupererAsync(Greffe, default);
        var pages = inpi.Appels.Where(a => a.Contains("page=")).Select(a => Regex.Match(a, @"&page=(\d+)").Groups[1].Value).Distinct().ToList();
        exiger(erreurs.Count == 0 && await N("edi.FluxEntrant WHERE CodeEdi='INPI_DAS' AND Etat=1") == 5 && pages.SequenceEqual(["1", "2", "3", "4"]), "pagination : 5 dépôts en pages de 2, tous reçus malgré deux 503 et un jeton périmé " + string.Join(" ", erreurs));
        exiger(inpi.Accuses.IsEmpty && await N("edi.RecuperationInpi WHERE AccuseTenteLe IS NOT NULL") == 0, "accusé : éteint par défaut, rien n'est envoyé à l'INPI");
        exiger((await lecture.RecupererAsync(Greffe, default)).Count == 0 && await N("edi.FichierEntrant") == 5, "second passage sans accusé : rien n'est repris");
        exiger((string?)await Scalaire(edi, "SELECT TOP (1) Nom FROM edi.PieceJointeEntrant WHERE Type='PDF' ORDER BY Id") == "80010-Piece n° 0.pdf" &&
            ((string?)await Scalaire(edi, "SELECT TOP (1) Reference FROM edi.FluxEntrant ORDER BY Id"))!.Contains("Deno=L'ESSAI"), "noms de pièces et apostrophes redressés comme RIG v2 : " + await Scalaire(edi, "SELECT TOP (1) Nom FROM edi.PieceJointeEntrant WHERE Type='PDF' ORDER BY Id"));

        var complet = Ouvrir((RecuperationInpi.CleAccuser, "oui"));
        erreurs = await complet.RecupererAsync(Greffe, default);
        await complet.RecupererAsync(Greffe, default);
        exiger(erreurs.Count == 0 && inpi.Accuses.Count == 5 && await N("edi.RecuperationInpi WHERE AccuseLe IS NOT NULL") == 5
            && inpi.Accuses.First().ToJsonString() == "{\"acteDepositValidationRequestAcknowledges\":[{\"acteDepositValidationRequest\":\"api/acte_deposit_validation_requests/8001\",\"status\":\"SUCCESS\",\"cause\":\"\"}]}",
            "accusé : un seul par dépôt, au format de RIG v2, rien au passage suivant " + string.Join(" ", erreurs));

        // Une pièce qui ne vient pas : rien n'est gardé à moitié, et le passage suivant reprend.
        inpi.Deposer(8010);
        inpi.PiecesEnPanne.Add(8010);
        erreurs = await complet.RecupererAsync(Greffe, default);
        exiger(erreurs.Count == 1 && erreurs[0].Contains("ne répond pas") && await N("edi.FichierEntrant WHERE Nom LIKE '%8010%'") == 0 && await N("edi.RecuperationInpi WHERE IdDemande=8010") == 0, "panne en cours de dépôt : rien n'est reçu, l'erreur est dite");
        inpi.PiecesEnPanne.Clear();
        exiger((await complet.RecupererAsync(Greffe, default)).Count == 0 && await N("edi.FichierEntrant WHERE Nom LIKE '%8010%'") == 1 && inpi.Accuses.Count == 6, "reprise après panne : reçu et accusé une fois");

        // L'INPI a enregistré l'accusé mais sa réponse s'est perdue ; jumeau : il ne l'a jamais eu.
        inpi.Deposer(8011);
        inpi.AccuseSansReponse = true;
        erreurs = await complet.RecupererAsync(Greffe, default);
        exiger(erreurs.Count == 1 && inpi.Accuses.Count == 7 && await N("edi.RecuperationInpi WHERE IdDemande=8011 AND AccuseTenteLe IS NOT NULL AND AccuseLe IS NULL") == 1, "réponse perdue : l'accusé reste en suspens");
        exiger((await complet.RecupererAsync(Greffe, default)).Count == 0 && inpi.Accuses.Count == 7 && await N("edi.RecuperationInpi WHERE AccuseLe IS NULL") == 0, "accusé en suspens : l'INPI l'a déjà, il n'est pas renvoyé");
        inpi.Deposer(8012);
        inpi.AccusePerdu = true;
        await complet.RecupererAsync(Greffe, default);
        exiger(inpi.Accuses.Count == 7 && (await complet.RecupererAsync(Greffe, default)).Count == 0 && inpi.Accuses.Count == 8, "jumeau : l'INPI ne l'a pas, il est envoyé une fois");

        // Arrêt entre la réception et la note : le zip est là, la ligne manque.
        await Sql(edi, "DELETE FROM edi.RecuperationInpi WHERE IdDemande=8012");
        (inpi.Depots[8012]["new"], inpi.Depots[8012]["lastAcknowledgeDate"]) = (true, null);
        exiger((await complet.RecupererAsync(Greffe, default)).Count == 0 && await N("edi.FichierEntrant WHERE Nom LIKE '%8012%'") == 1 && inpi.Accuses.Count == 9, "arrêt entre réception et note : pas reçu deux fois, l'accusé part");

        inpi.Deposer(8020);
        inpi.Deposer(8021, "A8020");
        erreurs = await complet.RecupererAsync(Greffe, default);
        exiger(erreurs.Count == 1 && erreurs[0].Contains("déjà présenté") && await N("edi.FichierEntrant WHERE Nom LIKE '%8020%'") == 1 && await N("edi.FichierEntrant WHERE Nom LIKE '%8021%'") == 0, "même numéro national deux fois : le plus petit identifiant est pris, l'autre laissé");
        inpi.Depots[8021]["new"] = false;
        inpi.Deposer(8030);
        inpi.Depots[8030]["acteDeposit"]!["referenceMandataire"] = null;
        erreurs = await complet.RecupererAsync(Greffe, default);
        exiger(erreurs.Count == 1 && inpi.Accuses.Last().ToJsonString().Contains("ERROR_OTHER") && (await complet.RecupererAsync(Greffe, default)).Count == 0, "dépôt refusé : l'accusé dit l'erreur, une fois");

        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Réponses réelles de l'INPI : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await ConversionsReellesAsync(exiger);
    }

    private static async Task ConversionsReellesAsync(Action<bool, string> exiger)
    {
        // Un élément nul ne dit rien de plus que son absence : la V2 les retire de ses zips (Inpi.SaveToXml) et les réécrit ou non selon la colonne.
        static XElement Net(XElement x)
        {
            foreach (var nul in x.Descendants().Where(e => (string?)e.Attribute(Nul) == "true").ToList()) nul.Remove();
            foreach (var e in x.DescendantsAndSelf()) e.ReplaceAttributes(e.Attributes().Where(a => !a.IsNamespaceDeclaration));
            return x;
        }
        static string? Premier(XElement a, XElement b, string chemin = "")
        {
            if (a.Name != b.Name) return $"{chemin}/{a.Name} -> {b.Name}";
            if (!a.HasElements && !b.HasElements) return a.Value.ReplaceLineEndings("\n") == b.Value.ReplaceLineEndings("\n") ? null : $"{chemin}/{a.Name}";
            var (x, y) = (a.Elements().ToList(), b.Elements().ToList());
            for (var i = 0; i < Math.Max(x.Count, y.Count); i++)
                if (i >= x.Count || i >= y.Count) return $"{chemin}/{a.Name}/{(i >= x.Count ? "+" + y[i].Name : "-" + x[i].Name)}";
                else if (Premier(x[i], y[i], chemin + "/" + a.Name) is { } d) return d;
            return null;
        }
        foreach (var (quoi, sql, convertir) in new (string, string, Func<string, string, byte[]>)[]
        {
            ("formalités", $"SELECT TOP (60) DMTLCF_ID_DMTLCF id, DMTLCF_JSON_FONCTIONNEL j, DMTLCF_XMLT x FROM dbo.DEMAT_LIASSE_CFE WHERE DMTLCF_DATE_CREATION >= '20250101' AND DATALENGTH(DMTLCF_JSON_FONCTIONNEL) > 0 ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', DMTLCF_ID_DMTLCF))",
                (j, _) => InpiConversion.Xml(InpiConversion.Objet<InpiFormaModele.FormaliteInpiNF>(j).formality!)),
            ("actes", $"SELECT TOP (40) DMTDAS_ID_DMTDAS id, NULL j, DMTDAS_XML_TECHNIQUE x FROM dbo.DEMAT_DAS WHERE DMTDAS_DATE_CREATION >= '20250401' AND DMTDAS_XML_TECHNIQUE LIKE '%<JsonComplet>{{%' ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', DMTDAS_ID_DMTDAS))",
                (_, json) => { var d = InpiConversion.Objet<InpiDasModele.DasInpi>(json); d.JsonComplet = json; return InpiConversion.Xml(d); }),
            ("comptes annuels", $"SELECT TOP (40) DMTDCA_ID_DMTDCA id, NULL j, DMTDCA_XMLT x FROM dbo.DEMAT_DCA WHERE DMTDCA_DATE_CREATION >= '20250401' AND DMTDCA_XMLT LIKE '%<JsonComplet>{{%' ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', DMTDCA_ID_DMTDCA))",
                (_, json) => { var d = InpiConversion.Objet<InpiDcaModele.DcaInpi>(json); d.JsonComplet = json; return InpiConversion.Xml(d); }),
        })
        {
            var cas = await Lignes(RigDev, sql);
            var ecarts = new List<string>();
            foreach (var c in cas)
            {
                var attendu = XElement.Parse((string)c["x"]!);
                string? ecart;
                try { ecart = Premier(Net(attendu), Net(XElement.Parse(Encoding.UTF8.GetString(convertir(c["j"] as string ?? "", attendu.Element("JsonComplet")?.Value ?? ""))))); }
                catch (Exception e) when (e is InvalidOperationException or System.Runtime.Serialization.SerializationException or System.Xml.XmlException) { ecart = e.GetType().Name + " " + (e.InnerException?.Message ?? e.Message); }
                if (ecart is not null) ecarts.Add($"{c["id"]} {ecart}");
            }
            foreach (var e in ecarts.Take(8)) Console.WriteLine($"  écart {quoi} {e}");
            exiger(cas.Count > 0 && ecarts.Count <= cas.Count / 10, $"réponses réelles de l'INPI, {quoi} tirés au sort : {cas.Count - ecarts.Count}/{cas.Count} converties comme RIG v2");
        }
    }
}
