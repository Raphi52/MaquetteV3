using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;

// LE BANC DU STOCKAGE DES ANALYSES DES DCA ET DES AVIS DES GREFFIERS (lot 4 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md,
// « Cas limites d'entree »).
//
// Le VRAI serveur (ServeurRig.Construire, en memoire) sur la COPIE DE DEV du poste (%LOCALAPPDATA%\RigV3\donnees-dev.json : SQL Server
// Docker 127.0.0.1,14330, greffe 3801 = copie de RIG_DEV), appele comme l'ecran l'appellera, au nom d'un agent de la copie qui n'est pas
// celui de l'utilisateur. Le banc exige :
//   1. la migration SOC-026 : jouee sur une base jetable apres SOC-025, ses gardes (une seule analyse en cours par flux, etat Finie avec
//      synthese, Impossible avec raison, JSON valide, un seul avis qui fait foi par controle) ; puis jouee sur la copie de dev, sans table v2,
//      ELLE SEULE : une autre migration en attente sur la copie partagee arrete le banc sans rien y jouer (MigrationCopieDevAsync) ;
//   2. l'empreinte de la ligne v2.DEMAT_DCA (base jetable, copie de la ligne 89220) : la meme d'une base a l'autre, inchangee par les colonnes
//      de suivi de RIG v2, changee par ce que le flux declare -> analyse perimee ; partage injoignable -> « on ne sait pas » ;
//   3. les routes, sur un dossier de pieces de TRAVAIL (copie locale des pieces de 89220 : le partage n'est jamais ecrit) : 400 (absent, non
//      numerique, negatif, nul), 404 flux inconnu, rien d'ecrit ; double lancement (sequentiel et 5 demandes simultanees) = une seule ligne ;
//      pieces absentes = « Impossible » avec la raison et le chemin ; une exception du moteur = « Impossible : erreur du moteur » ET une
//      erreur au journal du serveur ; avis remplace avec historique ; refus des avis (controle inconnu, analyse perimee, plus recente...) ;
//      pieces changees = analyse perimee, avis refuse, relance = nouvelle analyse ;
//   4. un lancement REEL sur le flux 89220 (reglage de dev Serveur/appsettings.Development.json, partage des pieces de RIG_DEV), lisible
//      par la route GET : il est garde dans la copie de dev, les analyses d'essai du banc en sont retirees ;
//   4 bis. (lot 5, l'ecran) les flux DCA d'un dossier : par numero de gestion et par SIREN (flux 89220, cloture du JSON INPI), 404, 400 ;
//   5. v2.* inchange : nombre de lignes et somme de controle de chaque table v2 de la copie de dev, avant / apres.

internal static class Programme
{
    private const int FluxReel = 89220, FluxSansPieces = 89216, FluxInconnu = 999_999_999;
    /// <summary>Le flux dont le moteur du banc simule la panne : n'importe quel autre flux de la copie. Nomme en dur (89213), il manquait a une copie neuve, dont le tirage change.</summary>
    private static int FluxEnPanne;
    private const string Panne = "panne simulée du banc";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly List<string> Echecs = [];
    private static int _ok;

    private static void Exiger(bool ok, string quoi)
    {
        if (ok) { _ok++; Console.WriteLine("OK     " + quoi); }
        else { Console.WriteLine("ECHEC  " + quoi); Echecs.Add(quoi); }
    }

    private static void Titre(string t) { Console.WriteLine(); Console.WriteLine("=== " + t); }

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var racine = new DirectoryInfo(AppContext.BaseDirectory);
        while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "Base", "migrations"))) racine = racine.Parent;
        if (racine is null) { Console.WriteLine("ECHEC  racine du dépôt introuvable au-dessus de " + AppContext.BaseDirectory); return 1; }
        var migrations = Path.Combine(racine.FullName, "Base", "migrations");

        var dev = DonneesDev.Lire();
        if (dev is null)
        {
            Console.WriteLine("ECHEC  copie de dev absente : %LOCALAPPDATA%\\RigV3\\donnees-dev.json introuvable (la préparer : .\\donnees-dev.ps1)");
            return 1;
        }
        BaseJetable.ExigerServeurLocal(dev.Base(dev.BaseV3));
        Console.WriteLine($"Copie de dev : {dev.Serveur}, base V3 {dev.BaseV3}, base commune {dev.Commune}, greffe {dev.Greffe}");

        await MigrationEtEmpreinteAsync(dev, migrations);
        if (Echecs.Count > 0)
        {
            // Une migration jouee sur la copie de dev (partagee par toutes les copies de travail du poste) ne se corrige plus : rien n'y est
            // joue tant que la base jetable ne la prouve pas.
            Console.WriteLine($"ROUGE : {Echecs.Count} échec(s) sur la base jetable ; la copie de dev n'est pas touchée");
            return 1;
        }
        if (!await MigrationCopieDevAsync(dev, migrations))
        {
            Console.WriteLine("ROUGE : la copie de dev partagée n'est pas à jour de ce code ; rien n'y a été joué");
            return 1;
        }
        var v2Avant = await InstantaneV2Async(dev);
        Console.WriteLine($"v2.* avant : {v2Avant.Count} tables, {v2Avant.Values.Sum(v => v.Lignes)} lignes");

        var agent = await AgentDuBancAsync(dev);
        Console.WriteLine($"Agent du banc : {agent} (l'agent de l'utilisateur, {dev.Compte}, n'est pas employé)");
        var essais = new HashSet<int>();
        int? reelle = null;
        var travail = Path.Combine(Path.GetTempPath(), $"AnalyseDcaStockageCheck-{Guid.NewGuid():N}");
        try
        {
            await RoutesSurPiecesDeTravailAsync(dev, agent, travail, essais);
            reelle = await LancementReelAsync(dev, agent, racine.FullName);
        }
        finally
        {
            await RetirerEssaisAsync(dev, essais);
            try { if (Directory.Exists(travail)) Directory.Delete(travail, recursive: true); }
            catch (IOException e) { Console.WriteLine($"(dossier de travail {travail} non retiré : {e.Message})"); }
        }

        Titre("v2.* inchangé (copie de dev)");
        var v2Apres = await InstantaneV2Async(dev);
        var changees = v2Avant.Keys.Union(v2Apres.Keys)
            .Where(t => !v2Avant.TryGetValue(t, out var a) || !v2Apres.TryGetValue(t, out var b) || a != b).ToList();
        Console.WriteLine($"v2.* avant : {v2Avant.Count} tables, {v2Avant.Values.Sum(v => v.Lignes)} lignes ; après : {v2Apres.Count} tables, {v2Apres.Values.Sum(v => v.Lignes)} lignes");
        Console.WriteLine($"v2.DEMAT_DCA : {v2Avant.GetValueOrDefault("DEMAT_DCA").Lignes} lignes avant, {v2Apres.GetValueOrDefault("DEMAT_DCA").Lignes} après ; v2.DEMANDE : {v2Avant.GetValueOrDefault("DEMANDE").Lignes} / {v2Apres.GetValueOrDefault("DEMANDE").Lignes}");
        Exiger(v2Avant.Count > 100 && changees.Count == 0,
            $"aucune table v2.* n'a bougé : {v2Avant.Count} tables, même nombre de lignes et même somme de contrôle avant / après{(changees.Count == 0 ? "" : " -- CHANGÉES : " + string.Join(", ", changees.Take(10)))}");

        if (reelle is { } r)
        {
            var reste = await Valeur<int>(dev.Base(dev.BaseV3), "SELECT COUNT(*) FROM soc.AnalyseDepot WHERE Id = @id;", ("@id", r));
            Exiger(reste == 1, $"l'analyse réelle n° {r} du flux {FluxReel} reste dans la copie de dev (lisible par GET {RoutesAnalyseDepots.PourFlux(dev.Greffe, FluxReel)})");
        }

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"VERT : {_ok} contrôles du stockage des analyses DCA et de leurs routes"
            : $"ROUGE : {Echecs.Count} échec(s) sur {_ok + Echecs.Count} contrôles");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // ==============================================================================================================================
    // 1-2. LA MIGRATION ET L'EMPREINTE DE LA LIGNE
    // ==============================================================================================================================

    private static async Task MigrationEtEmpreinteAsync(DonneesDev dev, string migrations)
    {
        Titre("migration SOC-026 sur une base jetable : ordre et gardes");
        await using (var jetable = await BaseJetable.CreerAsync("AnalyseDcaStockage"))
        {
            var rapport = await Migrateur.AppliquerAsync(jetable.Connexion, migrations);
            var rang026 = rapport.Jouees.ToList().IndexOf("SOC-026_analyse_depots");
            var rang025 = rapport.Jouees.ToList().FindIndex(m => m.StartsWith("SOC-025", StringComparison.Ordinal));
            Exiger(rang026 > rang025 && rang025 >= 0, $"SOC-026_analyse_depots jouée après SOC-025 ({rang026 + 1}e sur {rapport.Jouees.Count})");
            Exiger(await Valeur<int>(jetable.Connexion, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('v2');") == 0,
                   "la migration ne crée aucune table v2.*");

            // Les gardes de la base : les memes que celles du code, pour qu'une ecriture hors du serveur ne puisse pas les defaire.
            const string Inserer = "INSERT INTO soc.AnalyseDepot (IdFlux, VersionMoteur, EmpreinteFlux, EmpreintePieces, Etat, Raison, Synthese, Resultats, LanceePar, FinLe) VALUES ";
            var e = new string('A', 64);
            await Executer(jetable.Connexion, Inserer + $"(1, 'v', '{e}', '{e}', 'EnCours', NULL, NULL, NULL, 'banc', NULL);");
            Exiger(await ErreurSql(jetable.Connexion, Inserer + $"(1, 'v', '{e}', '{e}', 'EnCours', NULL, NULL, NULL, 'banc', NULL);") == 2601,
                   "deux analyses « EnCours » du même flux : refusées par la base (UX_AnalyseDepot_EnCours, erreur 2601)");
            await Executer(jetable.Connexion, Inserer + $"(2, 'v', '{e}', '{e}', 'EnCours', NULL, NULL, NULL, 'banc', NULL);");
            Exiger(true, "jumeau : une analyse « EnCours » d'un AUTRE flux est acceptée");
            Exiger(await ErreurSql(jetable.Connexion, Inserer + $"(3, 'v', '{e}', '{e}', 'Finie', NULL, NULL, '[]', 'banc', SYSDATETIME());") == 547,
                   "une analyse « Finie » sans synthèse : refusée (CK_AnalyseDepot_Finie)");
            Exiger(await ErreurSql(jetable.Connexion, Inserer + $"(3, 'v', '{e}', '{e}', 'Impossible', NULL, NULL, NULL, 'banc', SYSDATETIME());") == 547,
                   "une analyse « Impossible » sans raison : refusée (CK_AnalyseDepot_Raison)");
            Exiger(await ErreurSql(jetable.Connexion, Inserer + $"(3, 'v', '{e}', '{e}', 'Finie', NULL, 'AReviser', 'pas du json', 'banc', SYSDATETIME());") == 547,
                   "des résultats qui ne sont pas du JSON : refusés (CK_AnalyseDepot_Resultats)");
            await Executer(jetable.Connexion, Inserer + $"(3, 'v', '{e}', '{e}', 'Finie', NULL, 'AReviser', '[]', 'banc', SYSDATETIME());");
            Exiger(true, "jumeau : une analyse « Finie » avec sa synthèse et un JSON valide est acceptée");
            const string Avis = "INSERT INTO soc.AvisAnalyseDepot (IdAnalyse, Controle, DAccord, IdCompte, Agent, NomAgent) VALUES (3, 'c', 1, 1, 'banc', N'Banc');";
            await Executer(jetable.Connexion, Avis);
            Exiger(await ErreurSql(jetable.Connexion, Avis) == 2601, "deux avis qui font foi sur le même contrôle : refusés (UX_AvisAnalyseDepot_Actuel)");
            await Executer(jetable.Connexion, "UPDATE soc.AvisAnalyseDepot SET RemplaceLe = SYSDATETIME() WHERE IdAnalyse = 3; " + Avis);
            Exiger(await Valeur<int>(jetable.Connexion, "SELECT COUNT(*) FROM soc.AvisAnalyseDepot WHERE IdAnalyse = 3;") == 2,
                   "jumeau : l'avis précédent marqué remplacé, le nouveau est accepté et l'ancien reste");

            Titre("empreinte de la ligne v2.DEMAT_DCA (copie de la ligne 89220 dans la base jetable)");
            await Executer(jetable.Connexion, "IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2');");
            await Executer(jetable.Connexion, $"SELECT * INTO v2.DEMAT_DCA FROM [{dev.BaseV3}].v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA = {FluxReel};");
            static async Task<string?> Empreinte(string chaine, int idFlux = FluxReel)
            {
                await using var cn = new SqlConnection(chaine);
                await cn.OpenAsync();
                return await StockageAnalyses.EmpreinteFluxAsync(cn, idFlux, CancellationToken.None);
            }
            var deLaCopie = await Empreinte(dev.Base(dev.BaseV3));
            var initiale = await Empreinte(jetable.Connexion);
            Exiger(initiale is { Length: 64 } && initiale == deLaCopie, $"la même ligne donne la même empreinte d'une base à l'autre ({initiale?[..12]}…)");
            await Executer(jetable.Connexion, $"UPDATE v2.DEMAT_DCA SET DMTDCA_ETAT_TRAITEMENT = '9', DMTDCA_JSON_IA = '{{}}', DMTDCA_DATE_TRAITEMENT_IA = SYSDATETIME() WHERE DMTDCA_ID_DMTDCA = {FluxReel};");
            Exiger(await Empreinte(jetable.Connexion) == initiale,
                   "les colonnes de suivi de RIG v2 (état de traitement, JSON et date de son IA) ne changent pas l'empreinte : valider ne périme pas");
            await Executer(jetable.Connexion, $"UPDATE v2.DEMAT_DCA SET DMTDCA_RAISON_SOCIALE = 'SOCIETE CORRIGEE PAR LE BANC' WHERE DMTDCA_ID_DMTDCA = {FluxReel};");
            var corrigee = await Empreinte(jetable.Connexion);
            var (pieces, _) = StockageAnalyses.EtatDesPieces(new OptionsPieces { Racine = Path.GetTempPath() }, "banc", FluxReel);
            var analyse = new AnalyseStockee(1, FluxReel, MoteurAnalyse.Version, initiale!, pieces, "Finie", null, "AReviser", null, "[]", "banc", DateTime.Now, DateTime.Now);
            var (perimee, raison) = StockageAnalyses.Peremption(analyse, new EtatDuFlux(corrigee!, pieces, null), null);
            Exiger(corrigee != initiale && perimee == true && raison!.Contains("v2.DEMAT_DCA", StringComparison.Ordinal),
                   $"ce que le flux déclare a changé (raison sociale) : nouvelle empreinte, analyse périmée (« {raison} »)");
            var (aJour, _) = StockageAnalyses.Peremption(analyse, new EtatDuFlux(initiale!, pieces, null), null);
            Exiger(aJour == false, "jumeau : la même empreinte de ligne et de pièces = analyse à jour");
            Exiger(await Empreinte(jetable.Connexion, FluxInconnu) is null, "un flux absent de v2.DEMAT_DCA n'a pas d'empreinte (la route rend 404)");
            var injoignable = StockageAnalyses.EtatDesPieces(new OptionsPieces { Racine = Path.Combine(Path.GetTempPath(), $"partage-absent-{Guid.NewGuid():N}") }, "3801", FluxReel);
            var (inconnu, pourquoi) = StockageAnalyses.Peremption(analyse, new EtatDuFlux(initiale!, injoignable.Empreinte, injoignable.NonVerifiees), null);
            Exiger(inconnu is null && pourquoi!.Contains("partage injoignable", StringComparison.Ordinal),
                   $"pièces impossibles à lister (partage injoignable) : périmée = « on ne sait pas », jamais un faux « à jour » (« {pourquoi} »)");
        }
    }

    private const string SaMigration = "SOC-026_analyse_depots";

    /// <summary>
    /// SOC-026, la migration de CE banc, sur la copie de dev (base V3 et base commune), et elle seule. Cette copie est PARTAGEE par toutes les
    /// copies de travail du poste : ses autres migrations n'y entrent que par .\donnees-dev.ps1 lance du dossier principal, qui les joue PUIS
    /// importe ce que leurs tables attendent (Outils\Repetition\DonneesDev.cs, MettreAJourAsync et ImporterAsync), et qui donne un jeu a part
    /// a une copie de travail dont une migration retire ou renomme (JeuDeCopie.cs). Une autre migration en attente : rien n'est joue, le banc
    /// le dit et rend false. fix-ok: cause mesuree le 22/12/2026 (lot 42 du plan-78e3a1ea) -- ce banc jouait TOUTE migration en attente, depuis
    /// n'importe quelle copie : a 11:02, dans la suite du lot 38, REF-002, RCS-002 a 004, TRA-017... sans l'import, d'ou rcs.Identite,
    /// rcs.Adresse, rcs.Personne a 0 ligne et ref.DateTravail sans libelle sur la copie de tous (docs\reconstruction\phase-3-bilan.md, § 1.1).
    /// </summary>
    private static async Task<bool> MigrationCopieDevAsync(DonneesDev dev, string migrations)
    {
        Titre("migration SOC-026 sur la copie de dev (base V3 et base commune) : la sienne seule, jamais celle d'un autre");
        var tablesV2 = await Valeur<int>(dev.Base(dev.BaseV3), "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('v2');");
        var duCode = Migrateur.Lire(migrations).Select(m => m.Id).ToList();
        var attente = new Dictionary<string, List<string>>();
        foreach (var b in new[] { dev.BaseV3, dev.Commune })
        {
            var jouees = (await Migrateur.JoueesAsync(dev.Base(b))).ToHashSet(StringComparer.Ordinal);
            attente[b] = [.. duCode.Where(id => !jouees.Contains(id))];
        }
        var autres = attente.SelectMany(a => a.Value.Where(id => id != SaMigration).Select(id => $"{a.Key} : {id}")).ToList();
        Exiger(autres.Count == 0,
               autres.Count == 0
                   ? "aucune autre migration que SOC-026 n'attend sur la copie de dev partagée"
                   : $"la copie de dev partagée attend {autres.Count} migration(s) de ce code qui ne sont pas celle de ce banc ({string.Join(", ", autres)}) : " +
                     "le banc n'y joue rien (jouées sans l'import, leurs tables resteraient vides pour toutes les copies). Les jouer avec l'import : " +
                     ".\\donnees-dev.ps1 depuis le dossier principal, à jour de main ; puis relancer ce banc");
        if (autres.Count > 0) return false;
        foreach (var b in new[] { dev.BaseV3, dev.Commune })
        {
            IReadOnlyList<string> jouees = attente[b].Count == 0 ? [] : (await Migrateur.AppliquerAsync(dev.Base(b), migrations)).Jouees;
            Console.WriteLine($"{b} : {(jouees.Count == 0 ? "rien à jouer" : string.Join(", ", jouees) + " jouée(s)")}");
        }
        Exiger(await Valeur<int>(dev.Base(dev.BaseV3), $"SELECT COUNT(*) FROM rigv3.Migration WHERE Id = '{SaMigration}';") == 1
               && await Valeur<int>(dev.Base(dev.BaseV3), "SELECT COUNT(*) FROM sys.tables WHERE SCHEMA_NAME(schema_id) = 'soc' AND name IN ('AnalyseDepot', 'AvisAnalyseDepot');") == 2,
               $"SOC-026 inscrite au journal de {dev.BaseV3} (rigv3.Migration), soc.AnalyseDepot et soc.AvisAnalyseDepot présentes");
        Exiger(await Valeur<int>(dev.Base(dev.BaseV3), "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('v2');") == tablesV2,
               $"aucune table v2.* ajoutée ni retirée ({tablesV2})");
        return true;
    }

    // ==============================================================================================================================
    // 3. LES ROUTES, SUR UN DOSSIER DE PIECES DE TRAVAIL
    // ==============================================================================================================================

    private static async Task RoutesSurPiecesDeTravailAsync(DonneesDev dev, string agent, string travail, HashSet<int> essais)
    {
        FluxEnPanne = await Valeur<int>(dev.Base(dev.BaseV3), $"SELECT TOP (1) DMTDCA_ID_DMTDCA FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA NOT IN ({FluxReel}, {FluxSansPieces}) ORDER BY 1 DESC;");
        Titre("routes sur un dossier de pièces de travail (copie locale des pièces du flux 89220)");
        var partage = OptionsPieces.Lire(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [OptionsPieces.CleGreffes + ":" + dev.Greffe] = "9995",
        }).Build());
        var source = partage.DossierDuGreffe(dev.Greffe) is { } g ? OptionsPieces.DossierDuFlux(g, FluxReel) : null;
        if (source is null || !Directory.Exists(source))
        {
            Exiger(false, $"pièces du flux {FluxReel} joignables sur le partage de RIG_DEV ({source ?? partage.OrigineRacine})");
            return;
        }
        var dossierFlux = OptionsPieces.DossierDuFlux(Path.Combine(travail, "9995"), FluxReel);
        Directory.CreateDirectory(dossierFlux);
        foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(dossierFlux, Path.GetFileName(f)));
        Console.WriteLine($"{Directory.GetFiles(dossierFlux).Length} pièces copiées de {source} vers {dossierFlux}");

        var retenus = new ConcurrentDictionary<int, TaskCompletionSource>();
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            Configurer(s, dev);
            s.Configuration[OptionsPieces.CleRacine] = travail;
            s.Configuration[OptionsPieces.CleGreffes + ":" + dev.Greffe] = "9995";
            // Le moteur DU SERVEUR, enveloppe : une panne simulee sur un flux, une analyse retenue tant que le banc ne la libere pas.
            s.Services.AddSingleton<AnalyseDuGreffe>(sp =>
            {
                var reel = ModuleAnalyseDepots.Composer(sp.GetRequiredService<OptionsPieces>(), sp.GetRequiredService<OptionsLecteurIa>(),
                                                        sp.GetRequiredService<CatalogueGreffes>(), NullLogger.Instance);
                return async (cn, greffe, idFlux, ct) =>
                {
                    if (idFlux == FluxEnPanne) throw new InvalidOperationException(Panne);
                    if (retenus.TryGetValue(idFlux, out var porte)) await porte.Task.WaitAsync(ct);
                    return await reel(cn, greffe, idFlux, ct);
                };
            });
        });
        await app.StartAsync();
        var h = Client(app, agent);
        var baseV3 = dev.Base(dev.BaseV3);
        async Task<int> Analyses() => await Valeur<int>(baseV3, "SELECT COUNT(*) FROM soc.AnalyseDepot;");
        async Task<int> Avis() => await Valeur<int>(baseV3, "SELECT COUNT(*) FROM soc.AvisAnalyseDepot;");
        string Route(string flux) => RoutesAnalyseDepots.Flux.Replace("{greffe}", dev.Greffe).Replace("{flux?}", flux);
        var routeAvis = RoutesAnalyseDepots.PourAvis(dev.Greffe);

        // --- 400 et 404 : rien d'ecrit.
        Titre("identifiant absent, non numérique, négatif, nul : 400 ; flux inconnu : 404 ; rien d'écrit");
        var avant = await Analyses();
        foreach (var (flux, attendu) in new[] { ("", "absent"), ("abc", "non numérique"), ("12abc", "non numérique"), ("-5", "négatif"), ("0", "négatif ou nul"),
                                                ("99999999999", "non numérique") })
            foreach (var verbe in new[] { HttpMethod.Post, HttpMethod.Get })
            {
                var (code, corps) = await Appeler(h, verbe, Route(flux));
                Exiger(code == HttpStatusCode.BadRequest && Motif(corps).Contains(attendu, StringComparison.Ordinal),
                       $"{verbe} {Route(flux)} : 400 « {Motif(corps)} »");
            }
        Exiger(await Valeur<int>(baseV3, $"SELECT COUNT(*) FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA = {FluxInconnu};") == 0, $"le flux {FluxInconnu} n'existe pas dans la copie");
        foreach (var verbe in new[] { HttpMethod.Post, HttpMethod.Get })
        {
            var (code, corps) = await Appeler(h, verbe, Route(FluxInconnu.ToString(CultureInfo.InvariantCulture)));
            Exiger(code == HttpStatusCode.NotFound && Motif(corps).StartsWith("flux introuvable", StringComparison.Ordinal),
                   $"{verbe} flux inconnu {FluxInconnu} : 404 « {Motif(corps)} »");
        }
        Exiger(await Analyses() == avant, $"aucune analyse écrite par ces refus ({avant} avant, {await Analyses()} après)");
        var (codeSans, _) = await Appeler(Client(app, null), HttpMethod.Post, Route(FluxReel.ToString(CultureInfo.InvariantCulture)));
        Exiger(codeSans == HttpStatusCode.Unauthorized && await Analyses() == avant, "sans agent : 401, rien d'écrit");

        // --- Double lancement : une seule analyse en cours, la seconde demande rend celle-ci.
        Titre("double lancement : une seule analyse en cours par flux");
        var porte = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        retenus[FluxReel] = porte;
        var routeReel = Route(FluxReel.ToString(CultureInfo.InvariantCulture));
        var (c1, p1) = await Lancer(h, routeReel + "?forcer=true");
        if (p1?.Analyse is { } a1) essais.Add(a1.Id);
        Exiger(c1 == HttpStatusCode.Accepted && p1?.Analyse is { Etat: "EnCours" } && p1.Analyse.VersionMoteur == MoteurAnalyse.Version,
               $"1re demande (forcer) : 202, analyse n° {p1?.Analyse?.Id} « {p1?.Analyse?.Etat} », version {p1?.Analyse?.VersionMoteur}");
        var (c2, p2) = await Lancer(h, routeReel);
        var (c3, p3) = await Lancer(h, routeReel + "?forcer=true");
        Exiger(c2 == HttpStatusCode.OK && c3 == HttpStatusCode.OK && p2?.Analyse?.Id == p1?.Analyse?.Id && p3?.Analyse?.Id == p1?.Analyse?.Id
               && p2?.Analyse?.Etat == "EnCours",
               $"2e et 3e demandes (la 3e avec forcer) pendant l'analyse : 200, la même analyse n° {p2?.Analyse?.Id} « {p2?.Analyse?.Etat} »");
        var simultanees = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Lancer(h, routeReel + "?forcer=true")));
        Exiger(simultanees.All(x => x.Code == HttpStatusCode.OK && x.Reponse?.Analyse?.Id == p1?.Analyse?.Id),
               $"5 demandes simultanées : toutes rendent l'analyse n° {p1?.Analyse?.Id} ({string.Join(", ", simultanees.Select(x => $"{(int)x.Code}/{x.Reponse?.Analyse?.Id}"))})");
        Exiger(await Valeur<int>(baseV3, $"SELECT COUNT(*) FROM soc.AnalyseDepot WHERE IdFlux = {FluxReel} AND Etat = 'EnCours';") == 1
               && await Analyses() == avant + 1, $"une seule ligne écrite pour ces 8 demandes ({await Analyses() - avant})");
        porte.SetResult();
        var finie = await AttendreFin(h, routeReel, p1?.Analyse?.Id);
        Exiger(finie is { Etat: "Finie", Synthese: not null, Resultats: { ValueKind: JsonValueKind.Array } r } && r.GetArrayLength() > 0 && finie.FinLe is not null,
               $"libérée, l'analyse n° {finie?.Id} finit : « {finie?.Etat} », synthèse {finie?.Synthese}, {finie?.Resultats?.GetArrayLength()} contrôles");
        if (finie is null) { await app.StopAsync(); return; }
        var (c4, p4) = await Lancer(h, routeReel);
        Exiger(c4 == HttpStatusCode.OK && p4?.Analyse?.Id == finie.Id && await Analyses() == avant + 1,
               $"relance sans « forcer » d'une analyse finie et à jour : 200, la dernière (n° {p4?.Analyse?.Id}), sans doublon");

        // --- Pieces absentes : enregistree « Impossible » avec la raison.
        Titre("dossier de pièces absent : analyse enregistrée « Impossible » avec la raison");
        var routeSans = Route(FluxSansPieces.ToString(CultureInfo.InvariantCulture));
        var (c5, p5) = await Lancer(h, routeSans + "?forcer=true");
        if (p5?.Analyse is { } a5) essais.Add(a5.Id);
        var sansPieces = await AttendreFin(h, routeSans, p5?.Analyse?.Id);
        Exiger(c5 == HttpStatusCode.Accepted && sansPieces is { Etat: "Impossible", Synthese: null } && sansPieces.Raison!.Contains("pièces introuvables", StringComparison.Ordinal)
               && sansPieces.Raison.Contains(FluxSansPieces.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal),
               $"flux {FluxSansPieces} : « {sansPieces?.Etat} : {sansPieces?.Raison} »");
        Exiger(sansPieces?.Resultats is { ValueKind: JsonValueKind.Array } rs && rs.GetArrayLength() > 0,
               $"les contrôles de la base restent visibles pour le greffier ({sansPieces?.Resultats?.GetArrayLength()})");

        // --- Exception du moteur : enregistree, jamais avalee.
        Titre("exception du moteur : « Impossible : erreur du moteur », et l'erreur au journal technique du serveur");
        var routePanne = Route(FluxEnPanne.ToString(CultureInfo.InvariantCulture));
        var (c6, p6) = await Lancer(h, routePanne + "?forcer=true");
        if (p6?.Analyse is { } a6) essais.Add(a6.Id);
        // Une minute suffit : la panne est immediate.
        var enPanne = await AttendreFin(h, routePanne, p6?.Analyse?.Id, TimeSpan.FromMinutes(1));
        Exiger(c6 == HttpStatusCode.Accepted && enPanne is { Etat: "Impossible" } && enPanne.Raison == $"erreur du moteur : InvalidOperationException : {Panne}",
               $"flux {FluxEnPanne} : « {enPanne?.Etat} : {enPanne?.Raison} »");
        // L'erreur va au journal technique (soc.ErreurTechnique de la base commune, SOC-017 : « jamais avalée en silence »), ecrit par une file
        // a part : on l'attend. Le moteur tourne HORS de la requete qui l'a lance (ExecutionAnalyses.Demarrer) : herite, le contexte de
        // la requete finie faisait lever ce journal, et l'erreur n'y arrivait jamais (mesure du 18/12/2026, defaut reinjecte : ce controle rouge).
        var commune = dev.Base(dev.Commune);
        var messageJournal = $"Analyse DCA n° {p6?.Analyse?.Id} (flux {FluxEnPanne}%";
        const string Journal = "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE @m AND Type = 'System.InvalidOperationException' AND Origine = @o AND Pile LIKE @p;";
        var journalisee = 0;
        for (var i = 0; i < 40 && journalisee == 0; i++)
        {
            if (i > 0) await Task.Delay(250);
            journalisee = await Valeur<int>(commune, Journal, ("@m", messageJournal), ("@o", OriginesErreur.Traitement), ("@p", $"%{Panne}%"));
        }
        Exiger(journalisee == 1, $"l'exception est au journal technique du serveur (soc.ErreurTechnique, origine « {OriginesErreur.Traitement} », {journalisee} ligne)");
        await Executer(commune, $"DELETE FROM soc.ErreurTechnique WHERE Message LIKE N'Analyse DCA n° {p6?.Analyse?.Id} (flux {FluxEnPanne}%' AND Pile LIKE N'%{Panne}%';");

        // --- Avis du greffier.
        Titre("avis du greffier : remplacé, historique gardé ; refus");
        var controle = finie.Resultats!.Value.EnumerateArray().First().GetProperty("id").GetString()!;
        var avisAvant = await Avis();
        var (c7, p7) = await DonnerAvis(h, routeAvis, new AvisEnvoye(finie.Id, controle, true, null));
        Exiger(c7 == HttpStatusCode.OK && p7?.Analyse?.Avis.SingleOrDefault(a => a.Controle == controle) is { DAccord: true, Remplaces: 0 } premier && premier.Agent == agent,
               $"1er avis « d'accord » sur « {controle} » : 200, il fait foi, donné par {agent}");
        var (c8, p8) = await DonnerAvis(h, routeAvis, new AvisEnvoye(finie.Id, controle, false, "La pièce citée n'est pas la bonne."));
        Exiger(c8 == HttpStatusCode.OK && p8?.Analyse?.Avis.Count(a => a.Controle == controle) == 1
               && p8.Analyse.Avis.Single(a => a.Controle == controle) is { DAccord: false, Remplaces: 1, Commentaire: "La pièce citée n'est pas la bonne." },
               "2e avis « pas d'accord » : il remplace le 1er (un seul fait foi, 1 remplacé)");
        var historique = await Lignes(baseV3, "SELECT DAccord, CASE WHEN RemplaceLe IS NULL THEN 1 ELSE 0 END FROM soc.AvisAnalyseDepot WHERE IdAnalyse = @a AND Controle = @c ORDER BY Id;",
                                      ("@a", finie.Id), ("@c", controle));
        Exiger(historique.Count == 2 && historique[0] is [true, 0] && historique[1] is [false, 1],
               $"historique en base : l'avis « d'accord » gardé, marqué remplacé ; « pas d'accord » fait foi ({string.Join(" ; ", historique.Select(l => $"accord={l[0]} actuel={l[1]}"))})");
        var avisRefus = await Avis();
        foreach (var (envoi, attendu, quoi) in new (AvisEnvoye, HttpStatusCode, string)[]
                 {
                     (new AvisEnvoye(finie.Id, "controle_inexistant_du_banc", true, null), HttpStatusCode.BadRequest, "inconnu"),
                     (new AvisEnvoye(0, controle, true, null), HttpStatusCode.BadRequest, "identifiant de l'analyse"),
                     (new AvisEnvoye(-3, controle, true, null), HttpStatusCode.BadRequest, "identifiant de l'analyse"),
                     (new AvisEnvoye(finie.Id, " ", true, null), HttpStatusCode.BadRequest, "contrôle absent"),
                     (new AvisEnvoye(finie.Id, controle, null, null), HttpStatusCode.BadRequest, "d'accord ou pas d'accord"),
                     (new AvisEnvoye(finie.Id, controle, true, new string('x', StockageAnalyses.LongueurCommentaire + 1)), HttpStatusCode.BadRequest, "trop long"),
                     (new AvisEnvoye(FluxInconnu, controle, true, null), HttpStatusCode.NotFound, "analyse introuvable"),
                     (new AvisEnvoye(p6?.Analyse?.Id ?? 0, controle, true, null), HttpStatusCode.BadRequest, "inconnu"),
                 })
        {
            var (code, corps) = await Appeler(h, HttpMethod.Post, routeAvis, envoi);
            Exiger(code == attendu && Motif(corps).Contains(quoi, StringComparison.Ordinal), $"avis refusé : {(int)code} « {Motif(corps)} »");
        }
        Exiger(await Avis() == avisRefus && avisRefus == avisAvant + 2, $"les refus n'écrivent aucun avis ({avisRefus - avisAvant} avis écrits en tout)");

        // --- Analyse perimee : les pieces du flux changent.
        Titre("pièces changées : analyse périmée, avis refusé, relance = nouvelle analyse");
        var ajoutee = Path.Combine(dossierFlux, "PJ_999-ajout-du-banc.pdf");
        File.Copy(Directory.GetFiles(dossierFlux).First(), ajoutee);
        var (_, lue) = await Lire(h, routeReel);
        Exiger(lue?.Analyse is { Perimee: true } l && l.Id == finie.Id && l.RaisonPerimee!.Contains("pièces", StringComparison.Ordinal),
               $"GET : l'analyse n° {lue?.Analyse?.Id} est périmée (« {lue?.Analyse?.RaisonPerimee} »)");
        var avisPerime = await Avis();
        var (c9, refusPerime) = await Appeler(h, HttpMethod.Post, routeAvis, new AvisEnvoye(finie.Id, controle, true, null));
        Exiger(c9 == HttpStatusCode.BadRequest && Motif(refusPerime).StartsWith("analyse périmée", StringComparison.Ordinal) && await Avis() == avisPerime,
               $"avis sur l'analyse périmée : 400 « {Motif(refusPerime)} », rien d'écrit");
        var (c10, p10) = await Lancer(h, routeReel);
        if (p10?.Analyse is { } a10) essais.Add(a10.Id);
        var relancee = await AttendreFin(h, routeReel, p10?.Analyse?.Id);
        Exiger(c10 == HttpStatusCode.Accepted && relancee is { Etat: "Finie", Perimee: false } && relancee.Id != finie.Id,
               $"relance sans « forcer » : 202, nouvelle analyse n° {relancee?.Id} « {relancee?.Etat} », à jour (les pièces ont changé, la dernière n'est pas rendue)");
        var (c11, refusAncienne) = await Appeler(h, HttpMethod.Post, routeAvis, new AvisEnvoye(finie.Id, controle, true, null));
        Exiger(c11 == HttpStatusCode.BadRequest && Motif(refusAncienne).Contains("plus récente", StringComparison.Ordinal),
               $"avis sur l'ancienne analyse : 400 « {Motif(refusAncienne)} »");
        var (c12, p12) = await DonnerAvis(h, routeAvis, new AvisEnvoye(relancee?.Id ?? 0, controle, true, "D'accord après relance."));
        Exiger(c12 == HttpStatusCode.OK && p12?.Analyse?.Avis.Single(a => a.Controle == controle) is { DAccord: true, Remplaces: 0 },
               "jumeau : un avis sur la nouvelle analyse, à jour, est accepté");
        File.Delete(ajoutee);
        await app.StopAsync();
    }

    // ==============================================================================================================================
    // 4. LE LANCEMENT REEL SUR LE FLUX 89220
    // ==============================================================================================================================

    private static async Task<int?> LancementReelAsync(DonneesDev dev, string agent, string racine)
    {
        Titre($"lancement réel sur le flux {FluxReel} (réglage de dev, partage des pièces de RIG_DEV, lecture IA fermée)");
        var reglageDev = Path.Combine(racine, "Serveur", "appsettings.Development.json");
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            Configurer(s, dev);
            s.Configuration.AddJsonFile(reglageDev, optional: false);
        });
        await app.StartAsync();
        var options = app.Services.GetRequiredService<OptionsPieces>();
        Exiger(options.DossierDuGreffe(dev.Greffe) is { } d && d.EndsWith(Path.Combine(OptionsPieces.Partage, "9995"), StringComparison.OrdinalIgnoreCase)
               && app.Services.GetRequiredService<OptionsLecteurIa>().Fermee() is not null,
               $"réglages du serveur : pièces du greffe {dev.Greffe} dans {options.DossierDuGreffe(dev.Greffe)} ({options.OrigineRacine}) ; lecture IA : {app.Services.GetRequiredService<OptionsLecteurIa>().Fermee()}");
        var h = Client(app, agent);
        await FluxDuDossierAsync(h, dev.Greffe);
        var route = RoutesAnalyseDepots.PourFlux(dev.Greffe, FluxReel);
        var (code, lancee) = await Lancer(h, route + "?forcer=true");
        var fin = await AttendreFin(h, route, lancee?.Analyse?.Id, TimeSpan.FromMinutes(5));
        var (codeGet, lue) = await Lire(h, route);
        var a = lue?.Analyse;
        Exiger(code == HttpStatusCode.Accepted && fin is not null && codeGet == HttpStatusCode.OK && a is { Etat: "Finie", Perimee: false, Resultats: not null }
               && a.Id == lancee?.Analyse?.Id && a.VersionMoteur == MoteurAnalyse.Version && a.LanceePar == agent,
               $"POST {route}?forcer=true : {(int)code}, puis GET : 200, analyse n° {a?.Id} « {a?.Etat} » (version {a?.VersionMoteur}, lancée par {a?.LanceePar}, à jour : {a?.Perimee}){(a?.Raison is { } r ? " -- " + r : "")}");
        if (a?.Resultats is not { ValueKind: JsonValueKind.Array } resultats) return a?.Id;
        var verdicts = resultats.EnumerateArray().GroupBy(e => e.GetProperty("verdict").GetString()).ToDictionary(g => g.Key ?? "?", g => g.Count());
        Console.WriteLine($"   synthèse {a.Synthese} ; {resultats.GetArrayLength()} contrôles : {string.Join(", ", verdicts.Select(v => $"{v.Key} {v.Value}"))} ; de {a.DebutLe:HH:mm:ss} à {a.FinLe:HH:mm:ss}");
        var parPiece = resultats.EnumerateArray().FirstOrDefault(e => e.GetProperty("verdict").GetString() == "Conforme"
            && e.TryGetProperty("preuve", out var p) && p.ValueKind == JsonValueKind.Object && p.GetProperty("deTrouve").TryGetProperty("piece", out var piece) && piece.ValueKind == JsonValueKind.String);
        Exiger(parPiece.ValueKind == JsonValueKind.Object,
               $"les pièces du partage ont été lues : « {(parPiece.ValueKind == JsonValueKind.Object ? parPiece.GetProperty("id").GetString() + " » Conforme sur « " + parPiece.GetProperty("preuve").GetProperty("deTrouve").GetProperty("piece").GetString() + " », page " + parPiece.GetProperty("preuve").GetProperty("deTrouve").GetProperty("page") : "aucun contrôle conforme sur pièce")} »");
        // Les controles de lecture (etage 2). La signature (presence_signature, signature_declaration_confidentialite) est tranchee par le
        // detecteur LOCAL quand le serveur le regle (lot 15 ; Serveur/appsettings.Development.json l'allume) : ce n'est pas la lecture IA.
        var etage2 = resultats.EnumerateArray().Where(e => e.GetProperty("etage").GetInt32() == 2).ToList();
        var ia = etage2.Where(e => !SignatureDca.Tranche(e.GetProperty("id").GetString()!)).ToList();
        // Depuis le lot 19, une lecture tentee par le code puis laissee a l'IA a pour raison « lecture par le code : … ; lecture IA non
        // branchee » : la porte fermee se lit dans la raison, ou qu'elle y soit.
        Exiger(ia.Count > 0 && ia.All(e => e.GetProperty("verdict").GetString() is "JeNeSaisPas" or "SansObjet")
               && ia.Any(e => e.GetProperty("raison").GetString()!.Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal)),
               $"porte IA fermée par défaut : les {ia.Count} contrôles de lecture par l'IA rendent « Je ne sais pas » ({MoteurAnalyse.IaNonBranchee}) ou « Sans objet », aucun n'est tranché "
               + $"({string.Join(" | ", ia.Select(e => e.GetProperty("id").GetString() + " " + e.GetProperty("verdict").GetString() + " : " + e.GetProperty("raison").GetString()))})");
        static bool PreuveSurPiece(JsonElement e) => e.TryGetProperty("preuve", out var p) && p.ValueKind == JsonValueKind.Object
            && p.TryGetProperty("deTrouve", out var t) && t.ValueKind == JsonValueKind.Object
            && t.TryGetProperty("piece", out var piece) && piece.ValueKind == JsonValueKind.String && t.TryGetProperty("page", out _);
        var parDetecteur = etage2.Where(e => SignatureDca.Tranche(e.GetProperty("id").GetString()!)).ToList();
        Exiger(parDetecteur.All(e => e.GetProperty("verdict").GetString() is "JeNeSaisPas" or "SansObjet"
                                     || (e.GetProperty("verdict").GetString() == "Conforme" && PreuveSurPiece(e))),
               $"signature : les {parDetecteur.Count} contrôle(s) tranché(s) par le détecteur local rendent « Conforme » avec leur pièce et leur page, "
               + "ou « Je ne sais pas » / « Sans objet », jamais « Non conforme » ni « Conforme » sans preuve "
               + $"({string.Join(", ", parDetecteur.Select(e => e.GetProperty("id").GetString() + " : " + e.GetProperty("verdict").GetString()))})");
        await app.StopAsync();
        // Une seule analyse reelle du banc reste dans la copie de dev : celles de ses passages precedents, sans avis, en sont retirees.
        await using (var cn = new SqlConnection(dev.Base(dev.BaseV3)))
        {
            await cn.OpenAsync();
            await using var cmd = new SqlCommand("""
                DELETE FROM soc.AnalyseDepot
                WHERE IdFlux = @flux AND LanceePar = @agent AND Id < @id
                  AND NOT EXISTS (SELECT 1 FROM soc.AvisAnalyseDepot AS v WHERE v.IdAnalyse = soc.AnalyseDepot.Id);
                """, cn);
            cmd.Parameters.AddWithValue("@flux", FluxReel);
            cmd.Parameters.AddWithValue("@agent", agent);
            cmd.Parameters.AddWithValue("@id", a.Id);
            if (await cmd.ExecuteNonQueryAsync() is var n and > 0) Console.WriteLine($"({n} analyse(s) réelle(s) d'un passage précédent du banc retirée(s))");
        }
        return a.Id;
    }

    // ==============================================================================================================================
    // 4 bis. LES FLUX D'UN DOSSIER (route ajoutee par le lot 5, l'ecran DCA : il ne connait que le numero de gestion ou le SIREN saisi)
    // ==============================================================================================================================

    private const string DossierReel = "2024B01668", SirenReel = "930538426";

    private static async Task FluxDuDossierAsync(HttpClient h, string greffe)
    {
        Titre($"les flux DCA d'un dossier (GET {RoutesAnalyseDepots.Dossier}), lecture seule");
        FluxDuDossier? Lu((HttpStatusCode Code, string Corps) r) => r.Code == HttpStatusCode.OK ? JsonSerializer.Deserialize<FluxDuDossier>(r.Corps, Web) : null;
        var parNumero = await Appeler(h, HttpMethod.Get, RoutesAnalyseDepots.PourDossier(greffe, DossierReel));
        var lu = Lu(parNumero);
        var f = lu?.Flux.FirstOrDefault(x => x.IdFlux == FluxReel);
        Exiger(parNumero.Code == HttpStatusCode.OK && lu?.NumeroGestion == DossierReel && f is { IdDemande: 7080016, EtatDemande: "V", Cloture: "2025-12-31" }
               && f.Origine.StartsWith("INPI", StringComparison.Ordinal),
               $"dossier {DossierReel} : {(int)parNumero.Code}, {lu?.Flux.Count} flux, dont {FluxReel} (demande {f?.IdDemande}, état {f?.EtatDemande}, {f?.Origine}, "
               + $"clôture {f?.Cloture} lue dans le JSON INPI : la colonne DMTDCA_DATE_CLOTURE d'un flux INPI est vide)");
        var parSiren = await Appeler(h, HttpMethod.Get, RoutesAnalyseDepots.PourDossier(greffe, SirenReel));
        Exiger(parSiren.Code == HttpStatusCode.OK && Lu(parSiren)?.NumeroGestion == DossierReel && Lu(parSiren)!.Flux.Any(x => x.IdFlux == FluxReel),
               $"SIREN {SirenReel} : {(int)parSiren.Code}, le dernier dossier de ce SIREN ({Lu(parSiren)?.NumeroGestion}) et le même flux {FluxReel}");
        var inconnu = await Appeler(h, HttpMethod.Get, RoutesAnalyseDepots.PourDossier(greffe, new string('9', 30)));
        Exiger(inconnu.Code == HttpStatusCode.NotFound && Motif(inconnu.Corps).StartsWith("dossier introuvable", StringComparison.Ordinal),
               $"30 caractères (la borne admise) inconnus : {(int)inconnu.Code} « {Motif(inconnu.Corps)} »");
        var long31 = await Appeler(h, HttpMethod.Get, RoutesAnalyseDepots.PourDossier(greffe, new string('9', 31)));
        Exiger(long31.Code == HttpStatusCode.BadRequest && Motif(long31.Corps).Contains("trop long", StringComparison.Ordinal),
               $"31 caractères : {(int)long31.Code} « {Motif(long31.Corps)} »");
        var blanc = await Appeler(h, HttpMethod.Get, RoutesAnalyseDepots.PourDossier(greffe, "   "));
        Exiger(blanc.Code == HttpStatusCode.BadRequest && Motif(blanc.Corps).StartsWith("dossier absent", StringComparison.Ordinal),
               $"dossier blanc : {(int)blanc.Code} « {Motif(blanc.Corps)} »");
    }

    // ==============================================================================================================================
    // OUTILS
    // ==============================================================================================================================

    private static void Configurer(WebApplicationBuilder s, DonneesDev dev)
    {
        s.WebHost.UseTestServer();
        s.Logging.SetMinimumLevel(LogLevel.Warning);
        s.Configuration["ConnectionStrings:" + BaseRig.NomConnexion] = dev.Base(dev.Commune);
        s.Configuration[CatalogueGreffes.CleAuthentification] = dev.Authentification;
    }

    private static HttpClient Client(WebApplication app, string? compte)
    {
        var h = app.GetTestServer().CreateClient();
        if (compte is not null) h.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte);
        return h;
    }

    private static async Task<(HttpStatusCode Code, string Corps)> Appeler(HttpClient h, HttpMethod verbe, string route, object? corps = null)
    {
        using var demande = new HttpRequestMessage(verbe, route);
        if (corps is not null) demande.Content = JsonContent.Create(corps, options: Web);
        using var reponse = await h.SendAsync(demande);
        return (reponse.StatusCode, await reponse.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpStatusCode Code, AnalyseDuFlux? Reponse)> Lancer(HttpClient h, string route) => Lu(await Appeler(h, HttpMethod.Post, route));
    private static async Task<(HttpStatusCode Code, AnalyseDuFlux? Reponse)> Lire(HttpClient h, string route) => Lu(await Appeler(h, HttpMethod.Get, route));
    private static async Task<(HttpStatusCode Code, AnalyseDuFlux? Reponse)> DonnerAvis(HttpClient h, string route, AvisEnvoye avis)
        => Lu(await Appeler(h, HttpMethod.Post, route, avis));

    private static (HttpStatusCode, AnalyseDuFlux?) Lu((HttpStatusCode Code, string Corps) r)
    {
        if ((int)r.Code is not (200 or 202)) Console.WriteLine($"   ({(int)r.Code} : {r.Corps[..Math.Min(r.Corps.Length, 300)]})");
        return (r.Code, (int)r.Code is 200 or 202 ? JsonSerializer.Deserialize<AnalyseDuFlux>(r.Corps, Web) : null);
    }

    private static string Motif(string corps)
    {
        try { return JsonSerializer.Deserialize<RefusGreffe>(corps, Web)?.Motif ?? corps; }
        catch (JsonException) { return corps; }
    }

    /// <summary>Relit le flux par GET jusqu'a ce que l'analyse <paramref name="id"/> ne soit plus « EnCours ».</summary>
    private static async Task<AnalyseEnregistree?> AttendreFin(HttpClient h, string route, int? id, TimeSpan? max = null)
    {
        if (id is null) return null;
        var limite = DateTime.UtcNow + (max ?? TimeSpan.FromMinutes(3));
        while (DateTime.UtcNow < limite)
        {
            var (_, lu) = await Lire(h, route);
            if (lu?.Analyse is { } a && a.Id == id && a.Etat != "EnCours") return a;
            await Task.Delay(250);
        }
        Console.WriteLine($"   (l'analyse n° {id} est encore en cours après {(max ?? TimeSpan.FromMinutes(3)).TotalMinutes} minutes)");
        return null;
    }

    /// <summary>Un agent admis de la copie qui n'est pas celui de l'utilisateur : arthur.lepley s'il l'est (CLAUDE.md, verifier-copie.ps1).</summary>
    private static async Task<string> AgentDuBancAsync(DonneesDev dev)
    {
        var admis = await Lignes(dev.Base(dev.BaseV3), """
            SELECT c.CompteWindows FROM soc.Compte AS c
            WHERE c.Desactive = 0 AND c.IdService IS NOT NULL AND c.CompteWindows <> @moi
              AND EXISTS (SELECT 1 FROM soc.CompteRole AS r WHERE r.IdCompte = c.Id)
            ORDER BY CASE WHEN c.CompteWindows = 'arthur.lepley' THEN 0 ELSE 1 END, c.CompteWindows;
            """, ("@moi", dev.Compte));
        return admis.Count > 0 ? (string)admis[0][0]! : throw new InvalidOperationException("aucun agent admis dans la copie de dev, hors celui de l'utilisateur");
    }

    /// <summary>Retire de la copie de dev les analyses d'essai du banc (dossier de pieces de travail, panne simulee) et leurs avis.</summary>
    private static async Task RetirerEssaisAsync(DonneesDev dev, HashSet<int> essais)
    {
        if (essais.Count == 0) return;
        var liste = string.Join(", ", essais.Order());
        await Executer(dev.Base(dev.BaseV3), $"DELETE FROM soc.AvisAnalyseDepot WHERE IdAnalyse IN ({liste}); DELETE FROM soc.AnalyseDepot WHERE Id IN ({liste});");
        Console.WriteLine($"(analyses d'essai retirées de la copie de dev : {liste})");
    }

    private static async Task<Dictionary<string, (long Lignes, int? Somme)>> InstantaneV2Async(DonneesDev dev)
    {
        var tables = (await Lignes(dev.Base(dev.BaseV3), "SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('v2') ORDER BY name;")).Select(l => (string)l[0]!).ToList();
        var etat = new Dictionary<string, (long, int?)>(StringComparer.OrdinalIgnoreCase);
        await using var cn = new SqlConnection(dev.Base(dev.BaseV3));
        await cn.OpenAsync();
        foreach (var t in tables)
        {
            try
            {
                await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM v2.[{t.Replace("]", "]]")}];", cn) { CommandTimeout = 120 };
                await using var r = await cmd.ExecuteReaderAsync();
                await r.ReadAsync();
                etat[t] = (r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt32(1));
            }
            catch (SqlException)
            {
                // Une table sans colonne comparable (BINARY_CHECKSUM) : son nombre de lignes seul.
                await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*) FROM v2.[{t.Replace("]", "]]")}];", cn) { CommandTimeout = 120 };
                etat[t] = ((long)(await cmd.ExecuteScalarAsync())!, null);
            }
        }
        return etat;
    }

    private static async Task Executer(string chaine, string sql)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Le numero de l'erreur SQL que <paramref name="sql"/> leve, 0 s'il passe.</summary>
    private static async Task<int> ErreurSql(string chaine, string sql)
    {
        try { await Executer(chaine, sql); return 0; }
        catch (SqlException e) { return e.Number; }
    }

    private static async Task<T> Valeur<T>(string chaine, string sql, params (string Nom, object Valeur)[] p)
        => (T)(await Lignes(chaine, sql, p))[0][0]!;

    private static async Task<List<object?[]>> Lignes(string chaine, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<object?[]>();
        while (await r.ReadAsync())
        {
            var l = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) l[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(l);
        }
        return lignes;
    }
}

/// <summary>La copie de dev du poste (%LOCALAPPDATA%\RigV3\donnees-dev.json, ecrit par donnees-dev.ps1) et le compte sa du SQL Server Docker.</summary>
internal sealed record DonneesDev(string Serveur, string BaseV3, string Commune, string Greffe, string Compte, string MotDePasse)
{
    public string Authentification => $"User ID=sa;Password={MotDePasse};TrustServerCertificate=True";

    public string Base(string nom) => new SqlConnectionStringBuilder($"Server={Serveur};Database={nom};{Authentification}") { ConnectTimeout = 15 }.ConnectionString;

    public static DonneesDev? Lire()
    {
        // RIGV3_DONNEES_DEV : un autre jeu (une copie jetable deja migree et importee), pour ne pas jouer une migration sur la base partagee.
        var fichier = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } autre ? autre
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(fichier)) return null;
        using var d = JsonDocument.Parse(File.ReadAllText(fichier));
        string T(string cle) => d.RootElement.GetProperty(cle).GetString()!;
        // Le mot de passe de sa : celui de docker-compose.yml, sauf RIGV3_SQL_MDP (donnees-dev.ps1, Base\BaseJetable.cs).
        var mdp = Environment.GetEnvironmentVariable("RIGV3_SQL_MDP") is { Length: > 0 } m ? m : "RigV3_dev_2026!";
        return new DonneesDev(T("serveur"), T("baseV3"), T("commune"), T("greffe"), T("compte"), mdp);
    }
}
