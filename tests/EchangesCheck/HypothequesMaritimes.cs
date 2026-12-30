using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Bancs;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

// LES HYPOTHÈQUES MARITIMES AU PORTAIL DES SÛRETÉS MOBILIÈRES (lot 19 du plan-30d57fd7) : « EchangesCheck --maritime ».
//   1. des inscriptions fabriquées, préparées par la V3 et par le code de RIG v2 compilé tel quel (TemoinMaritime.cs) : mêmes octets ;
//   2. l'envoi contre une DOUBLURE LOCALE sur 127.0.0.1 : numéro gardé, réponse perdue, refus, rejeu ;
//   3. avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (EDI_GREFFE_2025, lecture seule) : toutes les radiations gardées refaites, et les créations et modifications gardées reposées en base puis refaites.
internal static partial class BancDemat
{
    /// <summary>Le portail des sûretés mobilières.</summary>
    private sealed class DoublureSuretes : IDisposable
    {
        private readonly HttpListener ecoute = new();
        public readonly List<(string Appel, string Corps)> Recus = [];
        public readonly Dictionary<string, string> Connues = [];   // numéro d'inscription -> hypothequeUuid
        public bool PerdreLaReponse, Refuser;
        public string Adresse { get; }

        public DoublureSuretes()
        {
            for (var port = 22100; ; port++)
            {
                try { ecoute.Prefixes.Clear(); ecoute.Prefixes.Add($"http://127.0.0.1:{port}/"); ecoute.Start(); Adresse = $"http://127.0.0.1:{port}"; break; }
                catch (HttpListenerException) when (port < 22200) { }
            }
            _ = Task.Run(async () => { while (ecoute.IsListening) { try { Repondre(await ecoute.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { } } });
        }

        private void Repondre(HttpListenerContext c)
        {
            void Rendre(int code, object corps) { c.Response.StatusCode = code; c.Response.OutputStream.Write(JsonSerializer.SerializeToUtf8Bytes(corps)); c.Response.Close(); }
            var corps = new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEnd();
            var chemin = c.Request.Url!.AbsolutePath;
            if (chemin == "/connexion") { Rendre(200, new { token = "jeton" }); return; }
            if (c.Request.Headers["Authorization"] != "Bearer jeton") { Rendre(401, new { }); return; }
            if (c.Request.HttpMethod == "GET")
            {
                var numero = c.Request.QueryString["numInscription"]!;
                // Une hypothèque supprimée du même numéro, et celle d'un autre greffe : ni l'une ni l'autre ne compte.
                object Une(string greffe, string uuid, string supprimee) => new { donneesGenerales = new { hypothequeUuid = uuid, dateSuppression = supprimee }, infoHypotheque = new { codeGreffe = greffe, numInscription = numero } };
                Rendre(200, new { maritimeMortgage = new List<object> { Une("G" + Greffe, "supprimee", "2026-01-01"), Une("G9999", "ailleurs", "") }.Concat(Connues.TryGetValue(numero, out var u) ? [Une("G" + Greffe, u, "")] : []) });
                return;
            }
            lock (Recus) Recus.Add(($"{c.Request.HttpMethod} {c.Request.Url.PathAndQuery}", corps));
            if (Refuser) { Rendre(400, new { message = "refus du banc" }); return; }
            var uuid = c.Request.QueryString["hypothequeUuid"] ?? "";
            if (c.Request.HttpMethod == "POST")
            {
                uuid = $"uuid-{Connues.Count + 1}";
                Connues[JsonDocument.Parse(corps).RootElement.GetProperty("maritimeMortgage").GetProperty("infoHypotheque").GetProperty("numInscription").GetString()!] = uuid;
            }
            if (PerdreLaReponse) { PerdreLaReponse = false; Rendre(503, new { }); return; }
            Rendre(200, new { hypothequeUuid = uuid, message = "ok" });
        }

        public void Dispose() => ecoute.Close();
    }

    public static async Task HypothequesMaritimesAsync(string racine, string sourcesV2, Action<bool, string> exiger)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "hypothèques maritimes : " + quoi);
        await using var b = await BaseJetable.CreerAsync("Maritime");
        await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Jouer(b.Connexion, string.Concat(new[] { "rcs.Surete", "rcs.Navire", "rcs.CoproprieteNavire", "rcs.ActeSurete", "rcs.FormaliteSurete", "rcs.Note", "rcs.PartieSurete", "rcs.Adresse", "rcs.Identite", "rcs.EnvoiHypothequeMaritime" }.Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await using var cn = new SqlConnection(b.Connexion);
        await cn.OpenAsync();
        await using var edi = new SqlConnection(b.Connexion);   // en vrai, deux bases : une connexion chacune
        await edi.OpenAsync();
        var le = new DateTime(2026, 12, 30, 10, 0, 0);
        Func<DateTime> maintenant = () => le;
        Task<IReadOnlyList<string>> Preparer() => HypothequesMaritimes.PreparerAsync(cn, edi, Greffe, maintenant, null, default);
        async Task<string> Adresse(int a) => (string)(await Scalaire(b.Connexion, $"SELECT PreAdresse FROM rcs.Adresse WHERE Id = {a}"))!;
        async Task<(byte[] Flux, byte[] Fichier, string Reference, string Nom, string Type)> Prepare(string code, int id)
        {
            var l = (await Lignes(b.Connexion, $"SELECT TOP (1) x.Flux, x.Reference, x.Type, f.Contenu, f.Nom FROM edi.FluxSortant x JOIN edi.FichierSortant f ON f.Id = x.IdFichier WHERE x.CodeEdi = '{code}' AND x.RigId = {id} ORDER BY x.Id DESC")).Single();
            return ((byte[])l["Flux"]!, (byte[])l["Contenu"]!, (string)l["Reference"]!, (string)l["Nom"]!, (string)l["Type"]!);
        }
        Task<string?> Etat(int id) => Scalaire(b.Connexion, $"SELECT Etat FROM rcs.EnvoiHypothequeMaritime WHERE IdSurete = {id}").ContinueWith(t => t.Result as string);
        Task Poser(int id, string etat) => Jouer(b.Connexion, $"UPDATE rcs.EnvoiHypothequeMaritime SET Etat = '{etat}' WHERE IdSurete = {id}");

        // ---------------------------------------------------------------------------------------- 1. fabriquées, contre RIG v2
        await Sql(b.Connexion, """
            INSERT INTO rcs.TypeSurete (Code) SELECT 'Q' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete WHERE Code = 'Q');
            DELETE FROM rcs.TypeActeSurete WHERE Code IN ('ANOT', 'IND');
            INSERT INTO rcs.TypeActeSurete (Code, Libelle) VALUES ('ANOT', N'Acte notarié'), ('IND', N'Indéterminé');
            MERGE ref.Greffe AS c USING (VALUES ('3801', 'GRENOBLE')) AS l (Code, Ville) ON l.Code = c.Code WHEN MATCHED THEN UPDATE SET Ville = l.Ville WHEN NOT MATCHED THEN INSERT (Code, Ville) VALUES (l.Code, l.Ville);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, PreAdresse) VALUES (1, N'1 QUAI DU BANC 17000 LA ROCHELLE'), (2, N'2 RUE « DE L''ESSAI » / BÂT. A 38000 GRENOBLE'), (3, N'3 PLACE ÉLUE 38000 GRENOBLE');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            SET IDENTITY_INSERT rcs.Navire ON;
            INSERT INTO rcs.Navire (Id, Nom, Abrege, NumeroEnregistrement, Port, Registre, DomaineCommerce, Jauge, Nationalite, NomGardien) VALUES
                (1, N'L''ÉTOILE DU BANC', '', '900001', 'LR', 'RIF', 'PLAISANCE', 12.5, 'FRANCAISE', N'GARDIEN DU BANC'), (2, N'SANS RIEN', '', '900002', 'BR', NULL, NULL, NULL, NULL, NULL), (3, N'SANS NUMERO', '', NULL, 'BR', NULL, NULL, NULL, NULL, NULL);
            SET IDENTITY_INSERT rcs.Navire OFF;
            SET IDENTITY_INSERT rcs.CoproprieteNavire ON;
            INSERT INTO rcs.CoproprieteNavire (Id, IdNavire, IdIdentite, Part) VALUES (1, 1, 0, 33.333333), (2, 1, 0, 66.666667), (3, 2, 0, 100);
            SET IDENTITY_INSERT rcs.CoproprieteNavire OFF;
            SET IDENTITY_INSERT rcs.Surete ON;
            INSERT INTO rcs.Surete (Id, TypeSurete, NumeroInscription, IdSuretePrecedente, IdNavire, DateInscription, DateEffet, DatePeremption, DateDiffusion, MontantTotal, Monnaie, TauxInteret, DateExpiration, AvecArticle244, AvecDispositionsParticulieres) VALUES
                (1, 'Q', '2016EHM0001', NULL, 1, '20160104', NULL, '20260104', '20160104', 10, 'EUR', NULL, NULL, 0, 0),
                (2, 'Q', '2026EHM0002', 1, 1, '20261229', '20261230', '20361229', '20261229', 125244.14, 'EUR', '4,85', '20401231', 1, 1),
                (3, 'Q', '2026EHM0003', NULL, 2, '20261229', NULL, NULL, '20261229', NULL, NULL, NULL, NULL, 0, 0),
                (4, 'Q', '2026EHM0004', NULL, NULL, '20261229', NULL, NULL, '20261229', 1, 'EUR', NULL, NULL, 0, 0),
                (5, 'Q', '2026EHM0005', NULL, 3, '20261229', NULL, NULL, '20261229', 1, 'EUR', NULL, NULL, 0, 0),
                (6, 'Q', '2026EHM0006', NULL, 2, '20261229', NULL, NULL, '20261229', 1, 'EUR', NULL, NULL, 0, 0);
            SET IDENTITY_INSERT rcs.Surete OFF;
            INSERT INTO rcs.ActeSurete (IdSurete, TypeActe, DateActe) VALUES (2, 'ANOT', '20261201'), (2, 'IND', NULL), (3, 'IND', '20261201');
            INSERT INTO rcs.FormaliteSurete (IdSurete, Nature, Ordre, DateEffet, Texte) VALUES (2, 'Mention', 1, '20261215', N'Cession « partielle »'), (2, 'Mention', 2, NULL, N'Sans date');
            INSERT INTO rcs.Note (IdSurete, Texte, EstDiffusable) VALUES (2, N'Première observation', 1), (2, N'Pour le greffe seul', 0), (2, N'Seconde / observation', 1);
            INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Patronyme, Prenoms, FormeJuridique, Siren, CodeGreffe, IdAdresse, IdAdresseDomicileElu, IdCoproprieteNavire) VALUES
                (1, 2, 'Creancier', 2, 'PM', N'BANQUE DU BANC', NULL, NULL, 'SA', '111111111', '3801', 1, 3, NULL), (2, 2, 'Creancier', 1, 'M', NULL, N'PRÊTEUR DU BANC', N'ESSAI', NULL, NULL, NULL, 2, NULL, NULL),
                (3, 2, 'Debiteur', 1, 'PM', N'ARMEMENT DU BANC', NULL, NULL, 'SARL', '222222222', '3801', 1, NULL, 1), (4, 2, 'Debiteur', 2, 'MME', NULL, N'DEBITRICE', N'ESSAI UN, ESSAI DEUX', NULL, NULL, NULL, 2, NULL, 2),
                (5, 3, 'Creancier', 1, 'PM', N'BANQUE DU BANC', NULL, NULL, NULL, NULL, '9999', NULL, NULL, NULL), (6, 3, 'Debiteur', 1, 'M', NULL, N'DEBITEUR', NULL, NULL, NULL, '9999', NULL, NULL, 3),
                (7, 6, 'Debiteur', 1, 'M', NULL, N'DEBITEUR', NULL, NULL, NULL, NULL, NULL, NULL, 3);
            INSERT INTO rcs.EnvoiHypothequeMaritime (IdSurete, Etat) VALUES (2, 'Nouveau'), (3, 'Nouveau'), (4, 'Nouveau'), (5, 'Nouveau'), (6, 'Nouveau');
            """);
        var cas = new List<(string Quoi, string Code, int Id)>();
        var donnes = new List<object>();
        async Task Noter(string quoi, string code, params int[] ids) { foreach (var id in ids) { cas.Add((quoi, code, id)); donnes.Add(await TemoinMaritime.CasAsync(cn, code, Greffe, id, Adresse)); } }
        var faits = new List<(byte[] Flux, byte[] Fichier, string Reference, string Nom, string Type, string Etat)?>();
        async Task Relever(string code, params int[] ids) { foreach (var id in ids) { var p = await Prepare(code, id); faits.Add((p.Flux, p.Fichier, p.Reference, p.Nom, p.Type, (await Etat(id))!)); } }

        await Noter("création", HypothequesMaritimes.CodeCreation, 2, 3, 4, 5, 6);
        var refus = await Preparer();
        await Relever(HypothequesMaritimes.CodeCreation, 2, 3);
        faits.AddRange([null, null, null]);
        Exiger(refus.Count == 3 && refus.All(r => r.Contains("impossible")) && await Etat(4) == "Nouveau", "sans navire, sans numéro d'enregistrement ou sans créancier : rien ne part, l'inscription reste à envoyer et le motif est dit");
        // Sans numéro du portail, une modification ne part pas ; avec lui, la modification puis la radiation d'un même coup.
        await Poser(2, "ModifieEtRadie");
        await Jouer(b.Connexion, "INSERT INTO rcs.FormaliteSurete (IdSurete, Nature, Ordre, DateEffet) VALUES (2, 'Radiation', 1, '20261230'); UPDATE rcs.EnvoiHypothequeMaritime SET Etat = 'EnvoyeBlockchain' WHERE IdSurete IN (4, 5, 6)");
        Exiger((await Preparer()).Any(r => r.Contains("UUID absent")) && await Etat(2) == "ModifieEtRadie", "sans le numéro du portail, ni modification ni radiation");
        await Jouer(b.Connexion, "UPDATE rcs.EnvoiHypothequeMaritime SET Uuid = 'essai-0002' WHERE IdSurete = 2; UPDATE rcs.EnvoiHypothequeMaritime SET Uuid = 'essai-0003', Etat = 'Radie' WHERE IdSurete = 3");
        await Noter("modification d'une inscription aussi radiée", HypothequesMaritimes.CodeModification, 2);
        await Poser(2, "Radie");
        await Noter("radiation", HypothequesMaritimes.CodeRadiation, 2, 3);   // la 3 n'a plus de radiation : elle est annulée
        await Poser(2, "ModifieEtRadie");
        var encore = await Preparer();
        await Relever(HypothequesMaritimes.CodeModification, 2);
        await Relever(HypothequesMaritimes.CodeRadiation, 2, 3);
        Exiger(encore.Count == 0 && await Etat(2) == "EnvoyeBlockchain", "une inscription modifiée puis radiée donne sa modification, puis sa radiation " + string.Join(" / ", encore));

        var temoin = await TemoinMaritime.JouerAsync(racine, sourcesV2, donnes);
        for (var n = 0; n < cas.Count; n++)
        {
            var (quoi, v2) = ($"{cas[n].Quoi} de l'inscription {cas[n].Id}", temoin[n]);
            if (faits[n] is not { } v3) { Exiger(v2.Erreur.Length > 0 && v2.Fichier.Length == 0, $"{quoi} : RIG v2 ne l'envoie pas non plus ({Court(v2.Erreur)})"); continue; }
            var ecart = !v2.Flux.SequenceEqual(v3.Flux) ? "flux, " + EcartOctets(v2.Flux, v3.Flux) : !v2.Fichier.SequenceEqual(v3.Fichier) ? "fichier, " + EcartOctets(v2.Fichier, v3.Fichier)
                : v2.Reference != v3.Reference ? Difference(v2.Reference, v3.Reference) : v2.Nom != v3.Nom ? Difference(v2.Nom, v3.Nom) : v2.TypeFlux != v3.Type ? Difference(v2.TypeFlux, v3.Type) : "";
            Exiger(ecart == "" && v2.Fichier.Length > 0, $"{quoi} : flux ({v2.Flux.Length} octets), fichier, référence et nom égaux au code de RIG v2 {ecart} {v2.Erreur}");
        }

        // ---------------------------------------------------------------------------------------- 2. l'envoi, contre la doublure
        await Jouer(b.Connexion, "DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant; UPDATE rcs.EnvoiHypothequeMaritime SET Uuid = NULL, Etat = 'Nouveau' WHERE IdSurete IN (2, 3)");
        using var doublure = new DoublureSuretes();
        IConfiguration Reglages(params (string Cle, string Valeur)[] autres) => new ConfigurationBuilder().AddInMemoryCollection(new (string Cle, string Valeur)[]
        {
            (HypothequesMaritimes.CleAdresse, doublure.Adresse), (HypothequesMaritimes.CleConnexion, "connexion"), (HypothequesMaritimes.CleHypotheque, "hypotheque"), (HypothequesMaritimes.CleModification, "modification"),
            (HypothequesMaritimes.CleRadiation, "radiation"), (HypothequesMaritimes.CleIdentifiant(Greffe), "essai"), (HypothequesMaritimes.CleMotDePasse(Greffe), "essai"), (HypothequesMaritimes.CleAttente, "0"),
        }.Concat(autres).ToDictionary(x => x.Cle, x => (string?)x.Valeur)).Build();
        var portail = HypothequesMaritimes.Portail.Ouvrir(Reglages(), Greffe);
        Task<IReadOnlyList<string>> Envoyer() => HypothequesMaritimes.EnvoyerAsync(cn, edi, portail, Greffe, maintenant, default);
        Task<string?> Uuid(int id) => Scalaire(b.Connexion, $"SELECT Uuid FROM rcs.EnvoiHypothequeMaritime WHERE IdSurete = {id}").ContinueWith(t => t.Result as string);
        await Preparer();
        // La première réponse se perd : le portail a créé l'hypothèque, la V3 ne le sait pas.
        doublure.PerdreLaReponse = true;
        var suspens = await Envoyer();
        Exiger(suspens.Count == 1 && suspens[0].Contains("en suspens") && await Uuid(2) is null && await Uuid(3) == "uuid-2" && doublure.Recus.Count == 2, "réponse perdue : l'envoi reste en suspens, celui d'une autre inscription passe " + string.Join(" / ", suspens));
        Exiger((await Envoyer()).Count == 0 && await Uuid(2) == "uuid-1" && doublure.Recus.Count == 2, "au tour suivant, l'hypothèque déjà créée est retrouvée au portail et n'est pas envoyée deux fois");
        Exiger((await Envoyer()).Count == 0 && (await Preparer()).Count == 0 && doublure.Recus.Count == 2, "rejoués, la préparation et l'envoi ne redisent rien");
        Exiger(doublure.Recus[0].Appel == "POST /hypotheque" && doublure.Recus[0].Corps == Encoding.UTF8.GetString((await Prepare(HypothequesMaritimes.CodeCreation, 2)).Fichier).TrimStart('\uFEFF'), "le portail reçoit le contenu préparé, par POST");
        await Poser(2, "ModifieEtRadie");
        Exiger((await Preparer()).Count == 0 && (await Envoyer()).Count == 0 && doublure.Recus.Skip(2).Select(r => r.Appel).SequenceEqual(["PUT /modification?hypothequeUuid=uuid-1", "PUT /radiation?hypothequeUuid=uuid-1"]), "la modification puis la radiation partent sous le numéro du portail");
        await Poser(3, "Radie");
        doublure.Refuser = true;
        await Preparer();
        var refuse = await Envoyer();
        Exiger(refuse.Count == 1 && refuse[0].Contains("échec") && !refuse[0].Contains("refus du banc") && (await Scalaire(b.Connexion, "SELECT TOP (1) Erreur FROM edi.FichierSortant ORDER BY Id DESC") as string)?.Contains("refus du banc") == true && (await Envoyer()).Count == 0,
            "un refus du portail est gardé sur le fichier, dit au journal sans son texte, et ne repart pas seul");
        doublure.Refuser = false;
        await Poser(3, "Radie");
        Exiger((await Preparer()).Count == 0 && (await Envoyer()).Count == 0 && doublure.Recus[^1].Appel == "PUT /radiation?hypothequeUuid=uuid-2", "remise à envoyer après un refus, elle repart");
        var reponse = Encoding.UTF8.GetString((byte[])(await Scalaire(b.Connexion, $"SELECT TOP (1) Xmlt FROM edi.FichierSortant WHERE CodeEdi = '{HypothequesMaritimes.CodeCreation}' ORDER BY Id DESC"))!);
        Exiger(reponse.Contains("<ReponseCreateMaritimeMortgage>") && reponse.Contains("<hypothequeUuid>uuid-2</hypothequeUuid>"), "la réponse du portail est gardée avec l'envoi, au nom de RIG v2");

        await MaritimesGardeesAsync(b.Connexion, cn, Adresse, Exiger);
    }

    private static string EcartOctets(byte[] a, byte[] b) => a.Length == b.Length || Encoding.UTF8.GetString(a) != Encoding.UTF8.GetString(b) ? Difference(Encoding.UTF8.GetString(a), Encoding.UTF8.GetString(b)) : $"{a.Length} octets contre {b.Length}";

    /// <summary>Ce que RIG v2 a vraiment envoyé et garde encore (EDI_GREFFE_2025). Les noms restent en base jetable : le banc ne dit que des numéros de flux.</summary>
    private static async Task MaritimesGardeesAsync(string connexion, SqlConnection cn, Func<int, Task<string>> adresse, Action<bool, string> Exiger)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Hypothèques maritimes gardées : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        var gardees = await Lignes(EdiDev, """
            SELECT x.FLUSOR_ID_FLUSOR id, RTRIM(x.FLUSOR_CODE_EDI) code, RTRIM(x.FLUSOR_CODE_GREFFE) greffe, x.FLUSOR_RIG_ID rig, x.FLUSOR_FLUX flux, x.FLUSOR_REFERENCE r, f.FICSOR_FICHIER fichier, f.FICSOR_NOM_FICHIER nom
            FROM dbo.FLUX_SORTANT x LEFT JOIN dbo.FICHIER_SORTANT f ON f.FICSOR_ID_FICSOR = x.FLUSOR_ID_FICSOR
            WHERE x.FLUSOR_CODE_EDI IN ('HYPOTHEQUE_MARITIME', 'HYPO_MARITIME_MODIF', 'HYPO_MARITIME_RADIE') AND x.FLUSOR_FLUX IS NOT NULL ORDER BY x.FLUSOR_ID_FLUSOR
            """);
        var (stricts, finsDeLigne, fichiers, ecarts) = (0, 0, 0, new List<string>());
        foreach (var g in gardees.Where(g => (string)g["code"]! == HypothequesMaritimes.CodeRadiation))
        {
            var recu = (byte[])g["flux"]!;
            var x = XDocument.Parse(Encoding.UTF8.GetString(recu).TrimStart('\uFEFF')).Root!;
            var date = DateTime.TryParse(x.Element("DateRadiation")?.Value, CultureInfo.InvariantCulture, out var d) ? d : (DateTime?)null;
            var refait = HypothequesMaritimes.FluxRadiation(x.Element("Uuid")!.Value, date);
            if (refait.SequenceEqual(recu)) stricts++;
            else if (Encoding.UTF8.GetString(refait).ReplaceLineEndings("\n") == Encoding.UTF8.GetString(recu).ReplaceLineEndings("\n")) finsDeLigne++;
            else ecarts.Add($"flux {g["id"]} : {EcartOctets(recu, refait)}");
            if (g["fichier"] is not byte[] fichier) continue;
            fichiers++;
            if (Encoding.UTF8.GetString(HypothequesMaritimes.FichierRadiation(date)).ReplaceLineEndings("\n") != Encoding.UTF8.GetString(fichier).ReplaceLineEndings("\n") || HypothequesMaritimes.NomFichier((string)g["greffe"]!, HypothequesMaritimes.CodeRadiation, (int)g["rig"]!) != (string?)g["nom"])
                ecarts.Add($"fichier du flux {g["id"]} : {EcartOctets(fichier, HypothequesMaritimes.FichierRadiation(date))}");
        }
        Exiger(stricts + finsDeLigne >= 30 && ecarts.Count == 0, $"radiations gardées par RIG v2 : {stricts} refaites à l'octet, {finsDeLigne} à la fin de ligne près, {fichiers} fichiers comparés, {ecarts.Count} écart(s) {string.Join(" ; ", ecarts.Take(3))}");

        // Une création ou une modification gardée redevient des lignes de la base V3, d'où la V3 la refait.
        var suivant = 1000;
        foreach (var g in gardees.Where(g => (string)g["code"]! != HypothequesMaritimes.CodeRadiation))
        {
            var id = suivant += 100;
            var (code, greffe, flux) = ((string)g["code"]!, (string)g["greffe"]!, (byte[])g["flux"]!);
            var m = JsonDocument.Parse(Encoding.UTF8.GetString(flux).TrimStart('\uFEFF')).RootElement.GetProperty("maritimeMortgage");
            static string? S(JsonElement e, string c) => e.TryGetProperty(c, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } t ? t : null;
            static object? D(string? t) => t is null ? null : DateTime.Parse(t, CultureInfo.InvariantCulture);
            static object? N(string? t) => t is null ? null : decimal.Parse(t, CultureInfo.GetCultureInfo("fr-FR"));
            var (dates, i, reference) = (m.GetProperty("donneesGenerales"), m.GetProperty("infoHypotheque"), new ParametresV2((string)g["r"]!));
            var vertu = S(i, "vertu")?.Split(" en date du ");
            var precedente = S(i, "numInscriptionAncienneInscription");
            if (precedente is not null) await Jouer(connexion, "SET IDENTITY_INSERT rcs.Surete ON; INSERT INTO rcs.Surete (Id, TypeSurete, NumeroInscription, DateInscription, DateDiffusion) VALUES (@i, 'Q', @n, '2000', '2000'); SET IDENTITY_INSERT rcs.Surete OFF", ("@i", id + 1), ("@n", precedente));
            await Jouer(connexion, """
                SET IDENTITY_INSERT rcs.Navire ON;
                INSERT INTO rcs.Navire (Id, Nom, Abrege, NumeroEnregistrement, Port, Registre, DomaineCommerce, Jauge, Nationalite, NomGardien) VALUES (@i, @nom, '', @enr, @port, @rif, @type, @jauge, @nat, @gardien);
                SET IDENTITY_INSERT rcs.Navire OFF;
                SET IDENTITY_INSERT rcs.Surete ON;
                INSERT INTO rcs.Surete (Id, TypeSurete, NumeroInscription, IdSuretePrecedente, IdNavire, DateInscription, DateEffet, DatePeremption, DateDiffusion, MontantTotal, Monnaie, TauxInteret, DateExpiration, AvecArticle244, AvecDispositionsParticulieres)
                VALUES (@i, 'Q', @num, @pre, @i, @ins, @eff, @per, '2000', @montant, @devise, @taux, @exi, @a244, @part);
                SET IDENTITY_INSERT rcs.Surete OFF;
                IF @vertu IS NOT NULL
                BEGIN
                    INSERT INTO rcs.TypeActeSurete (Code, Libelle) VALUES (CONCAT('X', @i), @vertu);
                    INSERT INTO rcs.ActeSurete (IdSurete, TypeActe, DateActe) VALUES (@i, CONCAT('X', @i), @acte);
                END
                INSERT INTO rcs.EnvoiHypothequeMaritime (IdSurete, Etat, Uuid) VALUES (@i, @etat, @uuid);
                """, ("@i", id), ("@nom", S(i, "nomNavire")), ("@enr", S(i, "numEnregistrementNavire")), ("@port", S(i, "nomPortAttache")?[..2]), ("@rif", dates.GetProperty("inscriptionRif").GetBoolean() ? "RIF" : null), ("@type", S(i, "typeNavire")),
                ("@jauge", N(S(i, "jauge"))), ("@nat", S(i, "nationaliteNavire")), ("@gardien", S(i, "nomGardien")), ("@num", S(i, "numInscription")), ("@pre", precedente is null ? null : id + 1), ("@ins", D(S(dates, "dateInscription"))),
                ("@eff", D(S(dates, "dateEffet"))), ("@per", D(S(dates, "datePeremption"))), ("@montant", N(S(i, "montantCreance"))), ("@devise", S(i, "deviseCreance")), ("@taux", S(i, "txInteret") is { Length: > 0 } t ? t[..^1] : null), ("@exi", D(S(i, "dateExigibiliteCreance"))),
                ("@a244", i.GetProperty("isDispositionParticuliereArticle244").GetBoolean()), ("@part", i.GetProperty("autresDispositionsContractuellesParticulieres").GetBoolean()), ("@vertu", vertu?[0]),
                ("@acte", vertu is [_, var signe] ? DateTime.ParseExact(signe, "dd/MM/yyyy", CultureInfo.InvariantCulture) : null), ("@etat", code == HypothequesMaritimes.CodeCreation ? "Nouveau" : "Modifie"), ("@uuid", reference.Lire("hypothequeUuid")));
            foreach (var x in i.GetProperty("mentions").EnumerateArray())
                await Jouer(connexion, "INSERT INTO rcs.FormaliteSurete (IdSurete, Nature, Ordre, DateEffet, Texte) VALUES (@i, 'Mention', 1, @d, @t)", ("@i", id), ("@d", D(S(x, "date"))), ("@t", S(x, "texte")));
            foreach (var x in m.GetProperty("observations").EnumerateArray()) await Jouer(connexion, "INSERT INTO rcs.Note (IdSurete, Texte, EstDiffusable) VALUES (@i, @t, 1)", ("@i", id), ("@t", x.GetString()));
            var rang = 0;
            async Task<int?> Ranger(string? texte)
            {
                if (texte is null) return null;
                var a = id + 10 + ++rang;
                await Jouer(connexion, "SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, PreAdresse) VALUES (@i, @t); SET IDENTITY_INSERT rcs.Adresse OFF", ("@i", a), ("@t", texte));
                return a;
            }
            var ordre = 0;
            async Task Partie(JsonElement p, string qualite, bool morale, string? denomination, string? patronyme, string? prenoms, string suffixe)
            {
                var n = id + 50 + ++ordre;
                object? part = N(S(p, "partDetentionNavire"));
                if (part is not null) await Jouer(connexion, "SET IDENTITY_INSERT rcs.CoproprieteNavire ON; INSERT INTO rcs.CoproprieteNavire (Id, IdNavire, IdIdentite, Part) VALUES (@n, @i, 0, @p); SET IDENTITY_INSERT rcs.CoproprieteNavire OFF", ("@n", n), ("@i", id), ("@p", part));
                var ressort = S(p, "ressort" + suffixe);
                if (qualite == "Debiteur" && S(p, "villeRCS") is { } ville)
                    await Jouer(connexion, "MERGE ref.Greffe AS c USING (SELECT @c Code, @v Ville) AS l ON l.Code = c.Code WHEN MATCHED THEN UPDATE SET Ville = l.Ville WHEN NOT MATCHED THEN INSERT (Code, Ville) VALUES (l.Code, l.Ville);", ("@c", ressort), ("@v", ville));
                var (chezLui, elu) = (await Ranger(S(p, (morale ? "adresseSiegeSocial" : "domicile") + suffixe)), await Ranger(S(p, "domiciliationElu")));
                await Sql(connexion, """
                    INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Patronyme, Prenoms, FormeJuridique, Siren, CodeGreffe, IdAdresse, IdAdresseDomicileElu, IdCoproprieteNavire)
                    VALUES (@n, @i, @q, @o, @c, @d, @p, @pre, @f, @s, @g, @a, @e, @cop);
                    UPDATE rcs.PartieSurete SET IdV2 = @v, TableV2 = @q WHERE Id = @n;
                    """, ("@n", n), ("@i", id), ("@q", qualite), ("@o", ordre), ("@c", morale ? "PM" : "M"), ("@d", denomination), ("@p", patronyme), ("@pre", prenoms), ("@f", S(p, "formeJuridique" + suffixe)), ("@s", S(p, "siren" + suffixe)),
                    ("@g", ressort), ("@a", chezLui), ("@e", elu), ("@cop", part is null ? null : n), ("@v", int.Parse(S(p, "id" + suffixe)!, CultureInfo.InvariantCulture)));
            }
            foreach (var p in m.GetProperty("creancier").EnumerateArray())
            {
                var morale = p.GetProperty("isMoraleCreancier").GetBoolean();
                await Partie(p, "Creancier", morale, morale ? S(p, "denominationPersonneMoraleCreancier") : null, morale ? null : S(p, "nomCreancier"), null, "Creancier");
            }
            foreach (var p in m.GetProperty("debiteur").EnumerateArray())
            {
                var morale = p.GetProperty("isMoraleDebiteur").GetBoolean();
                await Partie(p, "Debiteur", morale, S(p, "denominationPersonneMoraleDebiteur"), morale ? S(p, "nomUsage") : S(p, "nomDebiteur"), S(p, "prenomDebiteur"), "Debiteur");
            }
            await using var edi = new SqlConnection(connexion);
            await edi.OpenAsync();
            var erreurs = await HypothequesMaritimes.PreparerAsync(cn, edi, greffe, () => new DateTime(2026, 12, 30), null, default);
            var refaits = await Lignes(connexion, $"SELECT x.Flux, x.Reference, f.Contenu FROM edi.FluxSortant x JOIN edi.FichierSortant f ON f.Id = x.IdFichier WHERE x.RigId = {id}");
            if (refaits is not [var fait]) { Exiger(false, $"{code} gardé {g["id"]} : non refait, {string.Join(" / ", erreurs)}"); continue; }
            // Avant le 08/04/2025, RIG v2 écrivait une ligne vide dans un tableau vide : la version livrée (l'oracle) ne le fait plus.
            flux = Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(flux), @"\r\n +(?=\r\n)", ""));
            // Janvier 2025 : la version d'alors finissait ses lignes par \r\n, la version livrée (l'oracle, et l'envoi 181859214 du même greffe) par \n. Ce seul message est comparé à la fin de ligne près.
            if (Convert.ToInt32(g["id"], CultureInfo.InvariantCulture) == 93238156) flux = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(flux).Replace("\r\n", "\n"));
            var ecart = !flux.SequenceEqual((byte[])fait["Flux"]!) ? "flux, " + EcartOctets(flux, (byte[])fait["Flux"]!) : g["fichier"] is byte[] f && !f.SequenceEqual((byte[])fait["Contenu"]!) ? "fichier, " + EcartOctets(f, (byte[])fait["Contenu"]!)
                : (string)g["r"]! != (string)fait["Reference"]! ? "référence, " + Difference((string)g["r"]!, (string)fait["Reference"]!) : "";
            Exiger(ecart == "", $"{code} gardé {g["id"]} ({greffe}) refait depuis la base V3 : {flux.Length} octets{(g["fichier"] is byte[] ? " et son fichier" : "")} {ecart}");
        }
    }
}
