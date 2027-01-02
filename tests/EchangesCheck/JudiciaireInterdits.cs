using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Fnig;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ECHANGES JUDICIAIRES », LES INTERDITS DE GERER ET LE CASIER JUDICIAIRE (InterditsDeGerer.cs, CasierJudiciaireNational.cs), lot 17 du plan-9ec7f16d :
//   A. LE FNIG : TOUTES les demandes depuis 2025, declarees par la V3 et par le client de RIG v2 compile tel quel (OracleV2\OracleFnig.proj) au meme FAUX SERVICE local :
//      memes requetes (methode, adresse, agent, corps) ; la reference de l'echange comparee a l'archive ;
//   B. LES INTERDICTIONS ECHUES : toutes celles que l'archive des echanges garde, closes par la V3 ; reference, demande, edition comparees a RIG v2 ;
//   C. LE CASIER JUDICIAIRE : le vrai fichier de demandes que l'archive garde encore, refait ligne a ligne ; toutes les reponses qu'elle garde, rejouees ;
//   D. les refus et leurs jumeaux.
internal static partial class BancJudiciaire
{
    /// <summary>Un faux FNIG sur ce poste : il note ce qu'il recoit et repond ce que le banc decide. Rien ne sort de la machine.</summary>
    private sealed class FauxFnig : IDisposable
    {
        private readonly HttpListener _ecoute = new();
        public string Url { get; }
        public List<string> Requetes { get; } = [];
        /// <summary>Les en-tetes notes en plus au bout de chaque requete.</summary>
        public string[] Entetes { get; init; } = [];
        public Func<string, (int Code, string Corps)> Repondre { get; set; } = _ => (201, "{\"id\":\"3801-000000-TEST\"}");

        public FauxFnig()
        {
            using (var libre = new TcpListener(IPAddress.Loopback, 0)) { libre.Start(); Url = $"http://localhost:{((IPEndPoint)libre.LocalEndpoint).Port}"; }
            _ecoute.Prefixes.Add(Url + "/");
            _ecoute.Start();
            _ = Task.Run(async () =>
            {
                while (_ecoute.IsListening)
                {
                    HttpListenerContext c;
                    try { c = await _ecoute.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                    using var lecteur = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                    var requete = $"{c.Request.HttpMethod} {c.Request.RawUrl} | {c.Request.Headers["X-AUTH-USERNAME"]} | {c.Request.ContentType?.Split(';')[0]} | {await lecteur.ReadToEndAsync()}" + string.Concat(Entetes.Select(e => $" | {c.Request.Headers[e]}"));
                    lock (Requetes) Requetes.Add(requete);
                    var (code, corps) = Repondre(requete);
                    c.Response.StatusCode = code;
                    c.Response.ContentType = "application/json";
                    if (code != 204) await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(corps));
                    c.Response.Close();
                }
            });
        }

        public void Dispose() => _ecoute.Close();
    }

    private static async Task InterditsAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var commune = new BaseRig(b.ChaineCommune);
        await LiensDuJeu.SuspendreAsync(b.ChaineGreffe);
        await FnigAsync(b, edi, commune, racine, sourcesV2, (ok, quoi) => exigerBrut(ok, "FNIG : " + quoi));
        await ConsultationAsync(b, (ok, quoi) => exigerBrut(ok, "FNIG consulté : " + quoi));
        await EchuesAsync(b, edi, commune, (ok, quoi) => exigerBrut(ok, "Interdictions échues : " + quoi));
        await CasierAsync(b, edi, commune, (ok, quoi) => exigerBrut(ok, "Casier judiciaire : " + quoi));
    }

    /// <summary>Les lignes d'une table de RIG_DEV sous leurs noms V3 (la carte de l'import) ; jeu.* pose le nom de chacune sur son identite (Communs/LiensDuJeu.cs).</summary>
    private static Task PoserAsync(Banc b, CarteTable table, string filtre) =>
        Copier(b, $"SELECT {string.Join(", ", table.NomsCorrigeables.Select(c => $"{c.Key} AS {c.Value}"))} FROM dbo.{table.V2} WHERE {filtre}", "jeu." + table.V3.Replace("Nommee", "", StringComparison.Ordinal));

    private static async Task FnigAsync(Banc b, SqlConnection edi, BaseRig commune, string racine, string sourcesV2, Action<bool, string> exiger)
    {
        using var faux = new FauxFnig();
        EchangeFnig Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, new ConnecteurFnig(), NullLogger<EchangeFnig>.Instance);
        var configuration = Configuration(("Echanges:Fnig:Greffes", Greffe), ("Echanges:Fnig:Url", faux.Url));
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));
        var filtre = $"CFNIG_DATE_CREATION >= '{Depuis}'";
        await PoserAsync(b, Casiers.Interdiction, filtre);
        await PoserAsync(b, Casiers.Entreprise, $"CFNET_ID_CFNIG IN (SELECT CFNIG_ID_CFNIG FROM dbo.CASIER_JUDICIAIRE_FNIG WHERE {filtre})");
        var v2 = await Lire(b.Greffe, "SELECT Id i, NumeroFnig f FROM rcs.InterdictionGerer ORDER BY Id");
        await Lire(b.Greffe, "UPDATE rcs.InterdictionGerer SET Etat = 'AEnvoyer', EnvoyeeLe = NULL, NumeroFnig = NULL");
        exiger(await TourAsync(Echange(Configuration(("Echanges:Fnig:Url", faux.Url))), catalogue) == "" && faux.Requetes.Count == 0, "éteint par défaut : sans Echanges:Fnig:Greffes, rien n'est appelé");
        var avant = (await JournalAsync(b)).Count;
        await TourAsync(Echange(Configuration(("Echanges:Fnig:Greffes", Greffe))), catalogue);
        exiger(faux.Requetes.Count == 0 && string.Join(" ", (await JournalAsync(b)).Skip(avant)).Contains("Echanges:Fnig:Url est vide", StringComparison.Ordinal), "allumé sans adresse : rien n'est appelé, le journal dit quel réglage remplir");

        // --- A. Toutes les demandes ; le faux service rend a chacune le numero que le vrai avait rendu.
        var rang = 0;
        faux.Repondre = _ => (201, $"{{\"id\":\"{v2[rang++]["f"]}\"}}");
        await TourAsync(echange, catalogue);
        var requetesV3 = faux.Requetes.ToList();
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-fnig") + Path.DirectorySeparatorChar;
        var (construit, dit) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleFnig.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={sourcesV2}");
        exiger(construit == 0, "témoin : le client du FNIG de RIG v2 se compile tel quel (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", dit.Split('\n').Where(l => l.Contains("error")).Take(2))));
        if (construit != 0) return;
        var liste = Path.Combine(b.Dossier, "fnig.txt");
        async Task<List<string>> RigV2(params string[] lignes)
        {
            faux.Requetes.Clear();
            faux.Repondre = r => r.StartsWith("POST", StringComparison.Ordinal) ? (201, "{\"id\":\"X\"}") : (204, "");
            await File.WriteAllLinesAsync(liste, lignes);
            var (code, erreurs) = await Lancer(temoin + "OracleFnig.exe", "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True", faux.Url, liste);
            if (code != 0) exiger(false, "témoin : " + erreurs.Split('\n')[0]);
            return [.. faux.Requetes];
        }
        var requetesV2 = await RigV2([.. v2.Select(l => $"{l["i"]};Ajout")]);
        var identiques = requetesV2.Zip(requetesV3).Count(p => p.First == p.Second);
        exiger(v2.Count >= 32 && requetesV3.Count == v2.Count && identiques == v2.Count, $"{identiques}/{v2.Count} demandes depuis 2025 : la même requête que RIG v2 (méthode, adresse, agent, corps), reçue par un faux service local"
            + (identiques == v2.Count ? "" : " ; premier écart : " + string.Join(" <> ", requetesV2.Zip(requetesV3).Where(p => p.First != p.Second).Take(1).Select(p => { var i = p.First.Zip(p.Second).TakeWhile(c => c.First == c.Second).Count(); return $"position {i}, « {p.First[i..Math.Min(i + 12, p.First.Length)]} » / « {p.Second[i..Math.Min(i + 12, p.Second.Length)]} »"; }))));
        var etats = await Lire(b.Greffe, "SELECT Id i, NumeroFnig f, Etat e, ErreurEnvoi m, EnvoyeeLe d FROM rcs.InterdictionGerer ORDER BY Id");
        exiger(etats.Zip(v2).All(p => (string?)p.First["e"] == "Envoye" && Memes(p.First["f"], p.Second["f"]) && p.First["m"] is null && p.First["d"] is DateTime), "chaque demande porte son numéro national, à l'état « Envoye » que l'écran Demandes FNIG affiche");
        var archives = (await Lire(edi, $"SELECT FLUSOR_RIG_ID i, FLUSOR_REFERENCE r FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'FNIG' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_DATE_CREATION >= '{Depuis}' AND FLUSOR_REFERENCE LIKE 'Ajout%' AND FLUSOR_ETAT = 2", ("@g", Greffe)));
        var references = (await Lire(b.Commune, "SELECT RigId i, Reference r FROM edi.FluxSortant WHERE CodeEdi = 'FNIG' AND Etat = 2")).ToDictionary(l => (int)l["i"]!, l => (string)l["r"]!);
        var memes = archives.Count(a => references.GetValueOrDefault((int)a["i"]!) == (string)a["r"]!);
        exiger(archives.Count >= 20 && memes == archives.Count, $"{memes}/{archives.Count} références d'échange identiques à celles de RIG v2");

        // --- D. Une modification, une desactivation ; un refus du service, un champ manquant, un arret pendant l'appel.
        var (a, c) = ((int)v2[0]["i"]!, (int)v2[1]["i"]!);
        await Lire(b.Greffe, "UPDATE rcs.InterdictionGerer SET Etat = 'AEnvoyer', TypeDemande = 'Modification' WHERE Id = @a; UPDATE rcs.InterdictionGerer SET Etat = 'AEnvoyer', TypeDemande = 'Desactivation', RaisonAnnulation = 'Décision infirmée & annulée' WHERE Id = @c", ("@a", a), ("@c", c));
        faux.Requetes.Clear();
        faux.Repondre = _ => (204, "");
        await TourAsync(echange, catalogue);
        var suites = faux.Requetes.ToList();
        exiger(suites.Count == 2 && suites.SequenceEqual(await RigV2($"{a};Modification", $"{c};Desactivation")), $"une modification et une désactivation : les mêmes requêtes que RIG v2 ({string.Join(", ", suites.Select(s => s.Split(' ')[0]))})");
        async Task<(string Etat, string? Motif, int Appels)> Envoyer(string changement, (int, string) reponse)
        {
            await Lire(b.Greffe, $"UPDATE rcs.InterdictionGerer SET Etat = 'AEnvoyer', TypeDemande = 'Ajout'{changement} WHERE Id = @a", ("@a", a));
            faux.Requetes.Clear();
            faux.Repondre = _ => reponse;
            await TourAsync(echange, catalogue);
            var l = (await Lire(b.Greffe, "SELECT Etat e, ErreurEnvoi m FROM rcs.InterdictionGerer WHERE Id = @a", ("@a", a)))[0];
            return ((string)l["e"]!, l["m"] as string, faux.Requetes.Count);
        }
        var refuse = await Envoyer("", (400, "{\"errors\":{\"children\":{\"person\":{\"children\":{\"cityBirthplace\":{\"errors\":[\"Cette ville n'existe pas\"]}}}}}}"));
        exiger(refuse == ("Erreur", "cityBirthplace : Cette ville n'existe pas", 1), $"un jugement refusé par le FNIG : la demande passe en erreur avec son motif ({refuse.Etat}, {refuse.Motif})");
        var incomplete = await Envoyer(", Adresse = NULL, Ville = NULL", (201, "{\"id\":\"X\"}"));
        exiger(incomplete == ("Erreur", "Adresse non renseignée", 0), "une demande sans adresse n'est pas envoyée, au message de RIG v2");
        var bonne = await Envoyer(", Ville = 'GRENOBLE'", (201, "{\"id\":\"X\"}"));
        exiger(bonne == ("Envoye", null, 1), "la même, complétée, part");
    }

    /// <summary>« Vérifier » d'une immatriculation consulte le fichier (ConsultationFnig) : sur la base du greffe, contre le faux service. RIG v2 : ULT_DIRI_FNIG.cs, FnigService.GetPersonneJugements.</summary>
    private static async Task ConsultationAsync(Banc b, Action<bool, string> exiger)
    {
        using var faux = new FauxFnig();
        const string jugement = "[{\"judgments\":[{\"active\":true,\"cancel\":false,\"prohibitionTypeLabel\":\"Interdiction de gérer\",\"prohibitionStartDate\":\"2024-02-01\",\"prohibitionEndDate\":\"2029-02-01\",\"sanction\":\"5 ans\"}]}]";
        async Task<string> Verifier(string prenoms, bool verifier = true, string lieu = "ST BANC", DateTime? naissance = null, bool allumee = true)
        {
            ConsultationFnig.Service = new(Configuration((ConsultationFnig.CleGreffes, allumee ? Greffe : ""), (ConsultationFnig.CleUrl, faux.Url)));
            faux.Requetes.Clear();
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = new GesteEnCours(b.Greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()) { Verifier = verifier }, new Appelant(0, "agent.banc", "banc", false, false, false), DateTime.Now, new DistributeurNumeros());
            await using (var pose = new SqlCommand("DELETE FROM ref.InformationGreffe; INSERT INTO ref.InformationGreffe (CodeGreffe) VALUES ('" + Greffe + "'); UPDATE ref.Pays SET CodeInfogreffe = 'FR' WHERE Code = 'FRA'; IF @@ROWCOUNT = 0 INSERT INTO ref.Pays (Code, Libelle, CodeInfogreffe) VALUES ('FRA', 'France', 'FR');", b.Greffe, tx))
                await pose.ExecuteNonQueryAsync();
            await ConsultationFnig.SignalerAsync(geste, [new("M", "FICTIF", prenoms, naissance ?? new DateTime(1970, 3, 9), lieu, "FRA")], default);
            await tx.RollbackAsync();
            ConsultationFnig.Service = null;
            return string.Join(" / ", geste.Calcule.Calculs);
        }
        faux.Repondre = _ => (200, jugement);
        exiger(await Verifier("Jean", allumee: false) == "" && faux.Requetes.Count == 0, "consultation éteinte par défaut : « Vérifier » n'appelle personne");
        exiger(await Verifier("Jean", verifier: false) == "" && faux.Requetes.Count == 0, "un enregistrement n'appelle personne");
        exiger(await Verifier("Jean", lieu: "") == "" && faux.Requetes.Count == 0, "né en France sans commune : rien n'est demandé");
        var dit = await Verifier("Jean");
        exiger(dit == "Attention : interdiction de gérer sur M FICTIF Jean. Jugement de type Interdiction de gérer sur la période du 01/02/2024 au 01/02/2029 5 ans", $"une interdiction en cours avertit ({dit})");
        exiger(faux.Requetes is [var une] && une.StartsWith("GET /api/judgments?firstnames=Jean&lastname=FICTIF&birthday[day]=9&birthday[month]=3&birthday[year]=1970&countryBirthplace=FR&cityBirthplace=Saint%20Banc | agent.banc |", StringComparison.Ordinal), $"la demande de RIG v2, au nom de l'agent ({string.Join(" ; ", faux.Requetes)})");
        faux.Repondre = _ => (200, jugement.Replace("\"active\":true", "\"active\":false"));
        exiger(await Verifier("Jean") == "" && faux.Requetes.Count == 1, "un jugement qui n'est plus en cours n'avertit pas");
        faux.Repondre = r => r.Contains("firstnames=Jean&", StringComparison.Ordinal) ? (200, "\"Plusieurs personnes : affinez votre recherche\"") : (200, jugement);
        exiger((await Verifier("Jean Paul")).Contains("Jean Paul. Jugement", StringComparison.Ordinal) && faux.Requetes.Count == 2, "plusieurs inscrits : un prénom de plus, puis l'interdiction");
        exiger((await Verifier("Jean")).StartsWith("Il existe plusieurs inscrits au FNIG", StringComparison.Ordinal), "plusieurs inscrits et plus de prénom : l'agent complète");
        faux.Repondre = _ => (500, "{}");
        exiger(await Verifier("Jean") == "La consultation du Fichier National des Interdits de Gérer n'a pas abouti.", "service en panne : un avertissement, aucun blocage");
        faux.Repondre = _ => (204, "");
        exiger(await Verifier("Jean") == "" && faux.Requetes.Count == 1, "personne inconnue du fichier : rien n'est dit");
    }

    private static async Task EchuesAsync(Banc b, SqlConnection edi, BaseRig commune, Action<bool, string> exiger)
    {
        var archives = await Lire(edi, "SELECT FLUSOR_RIG_ID i, FLUSOR_REFERENCE r FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'INTERDICTION_GERER' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_ETAT = 2", ("@g", Greffe));
        var ids = string.Join(",", archives.Select(a => a["i"]).Distinct());
        // Les mentions telles qu'elles etaient avant que RIG v2 les close : la reference dit leur diffusion (« historique | diffusable »).
        await Lire(b.Greffe, "DELETE FROM rcs.Mention; DELETE FROM rcs.Dossier;");
        await Copier(b, $"SELECT MNTSP_ID_MNTSP Id, MNTOB_ID_DSRCS IdDossier, 1 Ordre, CONVERT(bit, 0) EstDiffusable, CONVERT(bit, 0) EstDiffusableHistorique, MNTSP_JUGEMENT_EN_DATE_DU DateJugement, MNTSP_DUREE_INTERDICTION DureeInterdiction FROM dbo.MENTION_SPECIAL JOIN dbo.MENTION_OBSERVATION ON MNTOB_ID_MNOBS = MNTSP_ID_MNOBS WHERE MNTSP_ID_MNTSP IN ({ids})", "rcs.Mention");
        await Copier(b, $"SELECT DISTINCT DSSRC_ID_DSRCS Id, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, CONVERT(date, '20000101') DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier FROM dbo.DOSSIER_RCS JOIN dbo.MENTION_OBSERVATION ON MNTOB_ID_DSRCS = DSSRC_ID_DSRCS JOIN dbo.MENTION_SPECIAL ON MNTOB_ID_MNOBS = MNTSP_ID_MNOBS WHERE MNTSP_ID_MNTSP IN ({ids})", "rcs.Dossier");
        foreach (var a in archives)
        {
            var c = ((string)a["r"]!).Split('|').Select(x => x.Trim()).ToList();
            await Lire(b.Greffe, "UPDATE rcs.Mention SET EstDiffusableHistorique = @h, EstDiffusable = @d WHERE Id = @i", ("@h", c[3] == "True"), ("@d", c[4] == "True"), ("@i", a["i"]));
        }
        // Le jumeau : la meme interdiction, encore en cours.
        await Lire(b.Greffe, "INSERT INTO rcs.Mention (IdDossier, Ordre, EstDiffusable, EstDiffusableHistorique, DateJugement, DureeInterdiction) SELECT TOP (1) IdDossier, 2, 1, 1, DATEADD(year, -1, GETDATE()), 60 FROM rcs.Mention");
        if ((await Lire(b.Greffe, "SELECT OBJECT_ID('jeu.LigneEditionV2') i"))[0]["i"] is null) await Copier(b, "SELECT TOP (0) * FROM dbo.LIGNE_EDITION", "jeu.LigneEditionV2");
        var configuration = Configuration(("Echanges:InterdictionsEchues:Greffes", Greffe));
        EchangeInterdictionsEchues Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeInterdictionsEchues>.Instance);
        var catalogue = new CatalogueGreffes(commune, configuration);
        exiger(await TourAsync(Echange(Configuration()), catalogue) == "", "éteint par défaut");
        var avant = (await JournalAsync(b)).Count;
        await TourAsync(Echange(configuration), catalogue);
        var journal = string.Join(" | ", (await JournalAsync(b)).Skip(avant).Take(2));
        var flux = (await Lire(b.Commune, "SELECT RigId i, Reference r, Etat e FROM edi.FluxSortant WHERE CodeEdi = 'INTERDICTION_GERER'")).ToDictionary(l => (int)l["i"]!);
        static string SansDemande(object? r) => r is string s && s.LastIndexOf("  (", StringComparison.Ordinal) is > 0 and var i ? s[..i] : "";
        var uniques = archives.GroupBy(a => (int)a["i"]!).Select(g => g.Last()).ToList();
        var (justes, ecarts) = (0, new List<string>());
        foreach (var a in uniques)
        {
            if (!flux.TryGetValue((int)a["i"]!, out var v3)) { ecarts.Add($"{a["i"]} (absente)"); continue; }
            const string sql = "SELECT DMND_NOM, DMND_CODE_PROSS, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_ARRIVEE_SAISIE, DMND_ID_DSRCS, ARRV_MODE_ARRIVEE, LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_ETAT_EDT, LGEDT_ETAT_TRS, LGEDT_SCEAU, LGEDT_IMP_BAC, LGEDT_DESTINATION_PHYSIQUE, LGEDT_EST_PDF, LGEDT_RECTO_VERSO, LGEDT_NOMBRE FROM {0}DEMANDE LEFT JOIN {0}ARRIVEE ON ARRV_ID_ARRV = DMND_ID_ARRV LEFT JOIN {0}LIGNE_EDITION ON LGEDT_ID_DMND = DMND_ID_DMND AND LGEDT_CODE_MODELE_DOC = 'KBISXML_1_PDF' WHERE DMND_NUM_DEMANDE = @n";
            static string Numero(object? r) => r is string s && s.Contains('(') ? s[(s.LastIndexOf('(') + 1)..^1] : "";
            var (dv2, dv3) = ((await Lire(b.Rig, sql.Replace("{0}", "dbo."), ("@n", Numero(a["r"])))).FirstOrDefault(), (await Lire(b.Greffe, LiensDuJeu.SurLesVues(sql.Replace("{0}", "v2.")), ("@n", Numero(v3["r"])))).FirstOrDefault());
            var differents = SansDemande(a["r"]) == SansDemande(v3["r"]) ? new List<string>() : ["référence"];
            if (dv2 is not null) differents.AddRange(dv2.Keys.Where(k => dv3 is null || !Memes(dv2[k], dv3[k])));
            if (differents.Count == 0) justes++; else ecarts.Add($"{a["i"]} ({string.Join(", ", differents)})");
        }
        exiger(uniques.Count >= 20 && justes >= uniques.Count * 0.9, $"{justes}/{uniques.Count} interdictions closes comme RIG v2 : mention, demande, Kbis à refaire{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(8)))}{(journal.Length == 0 ? "" : " ; journal : " + journal[..Math.Min(300, journal.Length)])}");
        var restent = await Lire(b.Greffe, "SELECT Ordre o FROM rcs.Mention WHERE EstDiffusable = 1 OR EstDiffusableHistorique = 1");
        exiger(restent.Count == 1 && Convert.ToInt32(restent[0]["o"], CultureInfo.InvariantCulture) == 2, "une interdiction encore en cours reste diffusée");
        exiger(Convert.ToInt32((await Lire(b.Greffe, "SELECT COUNT(*) n FROM rec.FileMessageBatch WHERE Parametres LIKE '%FORCE=1%'"))[0]["n"], CultureInfo.InvariantCulture) == uniques.Count, "le Kbis de chaque dossier est demandé à nouveau");
    }

    private static async Task CasierAsync(Banc b, SqlConnection edi, BaseRig commune, Action<bool, string> exiger)
    {
        Console.WriteLine($"INFO  : Casier judiciaire, {(await Lire(b.Rig, $"SELECT COUNT(*) n FROM CASIER_JUDICIAIRE WHERE CSRJD_DATE_HEURE_CREATION >= '{Depuis}' AND CSRJD_ENVOI_CJN IS NOT NULL"))[0]["n"]} demandes parties depuis 2025 dans RIG_DEV");
        var (reception, sortie) = (Path.Combine(b.Dossier, "cjn-recus"), Path.Combine(b.Dossier, "cjn-sortie"));
        Directory.CreateDirectory(reception);
        var configuration = Configuration(("Echanges:CasierJudiciaire:Greffes", Greffe), ("Echanges:CasierJudiciaire:DossierReception", reception), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie));
        EchangeCasierJudiciaire Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeCasierJudiciaire>.Instance);
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));

        // --- C1. Les demandes : le fichier de RIG v2 que l'archive garde, et les flux de ce greffe.
        var envoyes = await Lire(edi, "SELECT FLUSOR_ID_FLUSOR f, FLUSOR_DATE_CREATION d, FLUSOR_RIG_ID i, FLUSOR_FLUX x, FLUSOR_REFERENCE r, FLUSOR_ID_FICSOR s FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'CASIER_JUD' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_FLUX IS NOT NULL AND FLUSOR_ETAT = 2 ORDER BY FLUSOR_ID_FLUSOR", ("@g", Greffe));
        var fichierV2 = Encoding.UTF8.GetString((byte[])(await Lire(edi, "SELECT FICSOR_FICHIER x FROM FICHIER_SORTANT WHERE FICSOR_ID_FICSOR = @i", ("@i", envoyes[0]["s"])))[0]["x"]!).Split("\r\n");
        var casiers = string.Join(",", envoyes.Select(e => e["i"]));
        await PoserAsync(b, Casiers.Demande, $"CSRJD_ID_CSRJD IN ({casiers})");
        await Copier(b, "SELECT R_CODEGREFFE_VALEUR Code, R_CODEGREFFE_CODE_CJN CodeCasierJudiciaire FROM dbo.CODE_GREFFE", "ref.Greffe");
        await Copier(b, "SELECT R_PAYS_VALEUR Code, R_PAYS_CODE_PAYS_NUM CodeNumerique FROM dbo.PAYS", "ref.Pays");
        await Lire(b.Greffe, "DELETE FROM rcs.Mention; DELETE FROM rcs.Dossier; DELETE FROM rcs.Action;");
        await Copier(b, $"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_DSRCS IdDossier, 'X' CodeProcessus, '1' EtatAction FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN (SELECT CSRJD_ID_ACTRC FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD IN ({casiers}))", "rcs.Action");
        await Copier(b, $"SELECT DISTINCT DSSRC_ID_DSRCS Id, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, CONVERT(date, '20000101') DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS JOIN dbo.CASIER_JUDICIAIRE ON CSRJD_ID_ACTRC = ACTRC_ID_ACTRC WHERE CSRJD_ID_CSRJD IN ({casiers}))", "rcs.Dossier");
        // Ce qui a change depuis l'envoi : le dossier d'un agent commercial nait apres sa demande (712 des 713 demandes IRAC de l'archive n'en ont pas) ; une demande
        // rejetee puis corrigee est repartie plus tard, son casier n'est plus celui de ce fichier.
        foreach (var e in envoyes.Where(e => CasierJudiciaireNational.Lire((byte[])e["x"]!)["NumGestion"].Length == 0))
            await Lire(b.Greffe, "UPDATE rcs.Action SET IdDossier = NULL WHERE Id = (SELECT IdAction FROM rcs.DemandeCasier WHERE Id = @i)", ("@i", e["i"]));
        var dates = (await Lire(b.Greffe, "SELECT Id i, EnvoyeeLe d FROM rcs.DemandeCasier")).ToDictionary(l => (int)l["i"]!, l => l["d"] as DateTime?);
        var repartis = envoyes.Where(e => dates[(int)e["i"]!] is not { } d || Math.Abs((d - (DateTime)e["d"]!).TotalMinutes) > 5).Select(e => (int)e["i"]!).ToHashSet();
        await Lire(b.Greffe, "UPDATE rcs.DemandeCasier SET Etat = '1', EnvoyeeLe = NULL, RecueLe = NULL, CodesRejet = NULL, RejeteeLe = NULL");
        exiger(await TourAsync(Echange(Configuration((EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie))), catalogue) == "" && !Directory.Exists(sortie), "éteint par défaut : aucune demande ne part");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var deposes = Directory.Exists(sortie) ? Directory.GetFiles(sortie) : [];
        var fichierV3 = deposes.Length == 1 ? (await File.ReadAllTextAsync(deposes[0])).Split("\r\n") : [];
        var flux = (await Lire(b.Commune, "SELECT Id, RigId, Flux, Reference FROM edi.FluxSortant WHERE CodeEdi = 'CASIER_JUD'")).ToDictionary(f => (int)f["RigId"]!);
        var (justes, ecarts) = (0, new List<string>());
        string? LigneDe(string[] fichier, object? casier, object? idFlux) => fichier.SingleOrDefault(l => l.Length == 403 && l[40..72].Trim() == $"{Greffe}-{casier}-{idFlux}");
        foreach (var e in envoyes.Where(e => !repartis.Contains((int)e["i"]!)))
        {
            var v3 = flux.GetValueOrDefault((int)e["i"]!);
            // Le numero du flux est le seul champ qui change d'une base a l'autre.
            var (ligneV2, ligneV3) = (LigneDe(fichierV2, e["i"], e["f"]), v3 is null ? null : LigneDe(fichierV3, e["i"], v3["Id"]));
            var xml = v3 is null ? "" : Encoding.UTF8.GetString((byte[])v3["Flux"]!).Replace($"<idFlusor>{v3["Id"]}<", $"<idFlusor>{e["f"]}<");
            if (ligneV2 is not null && ligneV3 is not null && ligneV2.Remove(40, 32) == ligneV3.Remove(40, 32) && xml == Encoding.UTF8.GetString((byte[])e["x"]!) && Memes(v3!["Reference"], e["r"])) justes++;
            else ecarts.Add($"{e["i"]} ({(ligneV2 is null || ligneV3 is null ? "ligne absente" : ligneV2.Remove(40, 32) != ligneV3.Remove(40, 32) ? $"ligne, position {ligneV2.Zip(ligneV3).TakeWhile((c, i) => c.First == c.Second || i is >= 40 and < 72).Count()}" : xml != Encoding.UTF8.GetString((byte[])e["x"]!) ? PremierEcart((byte[])e["x"]!, Encoding.UTF8.GetBytes(xml)) : "référence")})");
        }
        var comparables = envoyes.Count - repartis.Count;
        exiger(comparables >= 100 && justes == comparables, $"{justes}/{comparables} demandes ({repartis.Count} autres, corrigées et renvoyées depuis, non comparables) : la ligne du fichier que RIG v2 a vraiment envoyé (403 caractères) et son flux, déposés et non envoyés{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(12)))}");
        exiger(fichierV3.Length == envoyes.Count + 2 && fichierV3[0].Length == 20 && fichierV3[0].EndsWith("02" + envoyes.Count.ToString("D5", CultureInfo.InvariantCulture), StringComparison.Ordinal) && fichierV2[0].Length == 20,
            $"l'en-tête compte ses lignes comme celui de RIG v2 ({(fichierV3.Length > 0 ? fichierV3[0][15..] : "aucun")})");

        // --- C2. Les retours : chaque reponse de l'archive refait sa ligne, sur la demande telle que RIG v2 l'avait envoyee.
        var retours = await Lire(edi, "SELECT FLUENT_RIG_ID i, FLUENT_DATE_RIG d, FLUENT_FLUX x, FLUENT_REFERENCE r FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'CASIER_JUD' AND FLUENT_CODE_GREFFE = @g AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT = 2 ORDER BY FLUENT_ID_FLUENT", ("@g", Greffe));
        var deja = envoyes.Select(e => (int)e["i"]!).ToHashSet();
        var autres = string.Join(",", retours.Select(r => (int)r["i"]!).Where(i => !deja.Contains(i)).Distinct().DefaultIfEmpty(0));
        await PoserAsync(b, Casiers.Demande, $"CSRJD_ID_CSRJD IN ({autres})");
        await Lire(b.Greffe, "UPDATE rcs.DemandeCasier SET Etat = '5', RecueLe = NULL, CodesRejet = NULL, RejeteeLe = NULL");
        await Lire(b.Commune, "DELETE FROM edi.FluxSortant WHERE CodeEdi = 'CASIER_JUD'");
        // Leur formalite est close et n'est pas inscrite : aucun document a classer, Word n'est pas appele. Le classement a sa section (« casier », CasierDossierNumerique.cs).
        var toutes = $"SELECT CSRJD_ID_ACTRC FROM dbo.CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD IN ({casiers},{autres})";
        await Lire(b.Greffe, "DELETE FROM rcs.Action");
        await Copier(b, $"SELECT ACTRC_ID_ACTRC Id, 'X' CodeProcessus, '1' EtatAction FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({toutes})", "rcs.Action");
        await Copier(b, $"SELECT ACTRC_ID_ACTRC DMND_ID_DMND, ACTRC_ID_ACTRC DMND_ID_ACTRC, 'X' DMND_CODE_PROSS, 'T' DMND_ETAT_DEMANDE FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({toutes})", "jeu.DemandeV2");
        var (rejets, reponses) = (new List<string> { "1" + "0000-1".PadRight(12) + "02" + "00001" + "000000" }, new List<string> { "1".PadRight(440) });
        foreach (var r in retours)
        {
            var f = CasierJudiciaireNational.Lire((byte[])r["x"]!);
            var (anomalie, reponse, idFlux) = (f["CodeAnomalie"], f["Reponse"], f["idFlusor"]);
            (f["CodeAnomalie"], f["LibelleAnomalie"], f["Reponse"]) = ("", "", "");
            await Lire(b.Commune, "SET IDENTITY_INSERT edi.FluxSortant ON; INSERT INTO edi.FluxSortant (Id, CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, CreeLe) VALUES (@id, 'CASIER_JUD', @g, 2, @x, 'XML', @r, SYSDATETIME()); SET IDENTITY_INSERT edi.FluxSortant OFF;",
                ("@id", int.Parse(idFlux, CultureInfo.InvariantCulture)), ("@g", Greffe), ("@x", CasierJudiciaireNational.Ecrire(f)), ("@r", r["i"]));
            var identifiant = $"{Greffe}-{r["i"]}-{idFlux}".PadRight(32);
            if (anomalie.Length > 0) rejets.Add(CasierJudiciaireNational.Ligne(f, Greffe) + anomalie.PadRight(10));
            else reponses.Add(("2".PadRight(52) + identifiant).PadRight(415) + reponse + new string(' ', 24));
        }
        async Task<string> Deposer(string nom, IEnumerable<string> lignes)
        {
            var avant = (await JournalAsync(b)).Count;
            await File.WriteAllTextAsync(Path.Combine(reception, nom), string.Concat(lignes.Select(l => l + "\r\n")));
            await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
            return string.Join(" | ", (await JournalAsync(b)).Skip(avant));
        }
        var journal = (rejets.Count > 1 ? await Deposer("NCJ-TF-REJET-B2_20261223", rejets) : "") + await Deposer("NCJ-TF-Reponse-B2_20261223", reponses);
        var entrants = (await Lire(b.Commune, "SELECT RigId i, Flux x, Reference r FROM edi.FluxEntrant WHERE CodeEdi = 'CASIER_JUD' AND Etat = 2")).ToDictionary(l => (int)l["i"]!);
        var (bons, ecartsRetour, compares) = (0, new List<string>(), 0);
        foreach (var r in retours)
        {
            var (v2, v3) = ((await Lire(b.Rig, "SELECT CSRJD_ETAT_CJN e, CSRJD_CODE_REJET c, CSRJD_RETOUR_CJN d FROM CASIER_JUDICIAIRE WHERE CSRJD_ID_CSRJD = @i", ("@i", r["i"])))[0], (await Lire(b.Greffe, "SELECT Etat e, CodesRejet c, RecueLe d FROM rcs.DemandeCasier WHERE Id = @i", ("@i", r["i"])))[0]);
            var recu = entrants.GetValueOrDefault((int)r["i"]!);
            var differents = new List<string>();
            // La trace de RIG v2 finit par la conclusion qu'elle a tiree : l'etat du casier en decoule (CasierJudiciaireEdiEntrant.cs:276-291).
            var conclusion = ((string)r["r"]!).EndsWith("(Rejet)", StringComparison.Ordinal) ? "2" : ((string)r["r"]!).EndsWith("(Néant)", StringComparison.Ordinal) ? "8" : "3";
            if (v3["e"] as string != conclusion) differents.Add($"état {conclusion}/{v3["e"]}");
            // L'archive s'arrete le 11/02/2026 ; RIG_DEV a rejoue ces memes fichiers les 20 et 23/07/2026 : ceux-la se comparent colonne a colonne. Les autres casiers ont
            // recu une AUTRE reponse entre-temps (19 et 20/02/2026) : leur etat d'aujourd'hui n'est plus celui de ce retour.
            if (v2["d"] is DateTime retour && retour >= new DateTime(2026, 7, 20))
            {
                compares++;
                if (!Memes(v2["e"], v3["e"])) differents.Add($"état {v2["e"]}/{v3["e"]}");
                if (!Memes(v2["c"], v3["c"])) differents.Add("code de rejet");
            }
            if (recu is null || !((byte[])recu["x"]!).AsSpan().SequenceEqual((byte[])r["x"]!)) differents.Add("flux" + (recu is null ? " absent" : " " + PremierEcart((byte[])r["x"]!, (byte[])recu["x"]!)));
            // L'archive est d'avant la 2026.6.5, qui a change la forme de la reference : la meme conclusion, sous la nouvelle.
            var champs = CasierJudiciaireNational.Lire((byte[])r["x"]!);
            var attendue = new References().Avec(("Motif", champs["CodeMotifDemande"]), ("Identite", $"{champs["NomPatronymique"]} {champs["Prenoms"]}".Trim()), ("NumDossier", champs["NumGestion"]),
                ("Reponse", conclusion switch { "2" => "Rejet", "8" => "Néant", _ => "A communiquer juge" })).ToString();
            if (recu is null || !Memes(recu["r"], attendue)) differents.Add("référence");
            if (v3["d"] is null) differents.Add("date de retour");
            if (differents.Count == 0) bons++; else ecartsRetour.Add($"{r["i"]} ({string.Join(", ", differents)})");
        }
        exiger(retours.Count >= 20 && compares >= 20 && bons == retours.Count, $"{bons}/{retours.Count} retours ({rejets.Count - 1} rejets, {reponses.Count - 1} réponses) : flux de RIG v2, référence de la 2026.6.5, et l'état que RIG v2 en a conclu ; pour {compares} que RIG_DEV a rejoués, état du casier et code de rejet{(ecartsRetour.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsRetour.Take(10)))}{(journal.Length == 0 ? "" : " ; journal : " + journal[..Math.Min(300, journal.Length)])}");

        // --- D. Une ligne inconnue au milieu, un fichier illisible, un fichier de demandes rejete en entier.
        var connu = (int)retours[0]["i"]!;
        await Lire(b.Greffe, "UPDATE rcs.DemandeCasier SET Etat = '5' WHERE Id = @i", ("@i", connu));
        string Reponse(string identifiant) => ("2".PadRight(52) + identifiant.PadRight(32)).PadRight(415) + "1" + new string(' ', 24);
        var melange = await Deposer("melange", ["1".PadRight(440), Reponse($"{Greffe}-1-999"), Reponse($"{Greffe}-{connu}-{CasierJudiciaireNational.Lire((byte[])retours[0]["x"]!)["idFlusor"]}")]);
        var etat = (string?)(await Lire(b.Greffe, "SELECT Etat e FROM rcs.DemandeCasier WHERE Id = @i", ("@i", connu)))[0]["e"];
        exiger(melange.Contains("ne correspond à aucune demande", StringComparison.Ordinal) && etat == "3", "une ligne inconnue est dite, l'autre réponse du fichier est intégrée (à communiquer au juge)");
        exiger((await Deposer("illisible", ["n'importe quoi", "x"])).Contains("n'a pas pu être déterminé", StringComparison.Ordinal), "un fichier d'une autre forme est refusé");
        var idFichier = (int)(await Lire(b.Commune, "SELECT TOP (1) Id FROM edi.FichierSortant WHERE CodeEdi = 'CASIER_JUD' ORDER BY Id DESC"))[0]["Id"]!;
        var enEntier = await Deposer("rejet-entier", ["1" + $"0000-{idFichier}".PadRight(12) + "02" + "00188" + "950000"]);
        exiger(enEntier.Contains("Différence entre le nombre", StringComparison.Ordinal) && (int)(await Lire(b.Commune, "SELECT Etat FROM edi.FichierSortant WHERE Id = @i", ("@i", idFichier)))[0]["Etat"]! == EtatsFichierSortant.ErreurConstruction, "un fichier de demandes rejeté en entier : il passe en erreur avec le motif");
        await Lire(b.Greffe, "DELETE FROM jeu.DemandeV2 WHERE DMND_CODE_PROSS = 'X'");
    }
}
