using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// LE BANC DES OUTILS DE JARVITEL POUR L'ANALYSE DES DCA (lot 21 du plan-d1e0a60a ; Pont/OutilsJarvitelAnalyseDca.cs ; cadrage :
// docs/analyse-dca/cadrage.md). Chaque outil est appele comme Autowin l'appelle (rig.mjs) : par le VRAI coeur des mains de Jarvitel (chaque
// appel tel que le serveur le remet, avec le fil de l'echange : plan-9741df71, lot 4), devant le VRAI serveur en memoire, au nom d'un agent de la copie qui n'est pas celui de l'utilisateur.
//
//   A. le catalogue : les cinq outils recenses, trois lectures (dca-a-traiter, dca-analyser, dca-examiner) et deux ecritures (dca-reclamer,
//      dca-valider) ; les cles qu'ils saisissent sont celles du descripteur PROC_DCA ; docs/jarvitel-mains.md les nomme ;
//   B. la regle du lot 20 (le geste vise le flux ANALYSE) : flux sans cloture, demande qui n'attend plus, flux plus recent du meme exercice ;
//   C. la COPIE DE DEV, lectures et refus : dca-a-traiter (le greffe, un dossier par numero et par SIREN), dca-examiner (chaque controle, son
//      verdict et sa preuve ; un flux INPI jamais analyse), dca-analyser (l'analyse a jour rendue sans doublon), dca-valider refuse sur le
//      flux 89220 « à revoir », dca-reclamer refuse (aucun motif propose, flux d'un autre dossier) ; v2.* et soc.Journal inchanges ;
//   D. une base JETABLE restauree de la copie de dev (jamais la copie elle-meme), ou le banc REMET EN ATTENTE deux flux INPI valides dans
//      RIG_DEV (89220 et 89210 : demande qualifiee, exercice non depose) : dca-a-traiter les liste ; dca-valider refuse « à revoir » sur un
//      depot qui attend ; dca-analyser lance une analyse reelle ; puis, sur des analyses FABRIQUEES par le banc (« Prêt à valider » est
//      impossible porte IA fermee, decision du chef), dca-valider et dca-reclamer preparent leur carte sur le flux analyse, RIEN n'est ecrit
//      tant que l'agent n'a pas confirme (refus : rien), puis le confirme ecrit le geste sur la demande de CE flux, « par Jarvitel » au journal ;
//      enfin dca-reclamer sur le flux valide est refuse par la regle du lot 20. Lot 22 : la reclamation preparee porte le flux analyse
//      (« Réclamation ou refus › Flux analysé ») ; sa date de cloture changee, le serveur la refuse avec la raison, rien n'est ecrit.
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE : un outil qui saisirait la cloture de l'exercice au lieu de celle du flux, ou qui oublierait
// PourquoiPasCeFlux, preparerait sur la demande validee (D, dernier bloc) ; une preparation sans « Vérifier » ecrirait avant le Confirmer
// (instantanes de D) ; un dca-valider qui ne lirait pas la synthese preparerait sur 89220 « à revoir » (C et D).

internal static class Programme
{
    private const int FluxValide = 89220, FluxReclame = 89210, FluxInconnu = 999_999_999;
    private const string DossierValide = "2024B01668", SirenValide = "930538426", CodeMotif = "9LIB";
    /// <summary>Le fil Autowin de l'echange que le banc joue (celui que rig.mjs lit dans AUTOWIN_CONVERSATION_ID).</summary>
    private const string Fil = "conv-2847";
    private static readonly List<string> Echecs = [];
    private static int _ok;

    private static void Exiger(bool ok, string quoi)
    {
        if (ok) { _ok++; Console.WriteLine("OK     " + quoi); }
        else { Console.WriteLine("ECHEC  " + quoi); Echecs.Add(quoi); }
    }

    private static void Titre(string t) { Console.WriteLine(); Console.WriteLine("=== " + t); }

    [STAThread]
    private static int Main() => MainAsync().GetAwaiter().GetResult();

    private static async Task<int> MainAsync()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var racine = new DirectoryInfo(AppContext.BaseDirectory);
        while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "Base", "migrations"))) racine = racine.Parent;
        if (racine is null) { Console.WriteLine("ECHEC  racine du dépôt introuvable au-dessus de " + AppContext.BaseDirectory); return 1; }

        Catalogue(racine.FullName);
        RegleDuLot20();

        var dev = DonneesDev.Lire();
        if (dev is null)
        {
            Console.WriteLine("ECHEC  copie de dev absente : %LOCALAPPDATA%\\RigV3\\donnees-dev.json introuvable (la préparer : .\\donnees-dev.ps1)");
            return 1;
        }
        BaseJetable.ExigerServeurLocal(dev.Base(dev.BaseV3));
        Console.WriteLine($"Copie de dev : {dev.Serveur}, base V3 {dev.BaseV3}, base commune {dev.Commune}, greffe {dev.Greffe}");
        var agent = await AgentDuBancAsync(dev);
        Console.WriteLine($"Agent du banc : {agent} (l'agent de l'utilisateur, {dev.Compte}, n'est pas employé)");

        var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var dossierPorte = Path.Combine(Path.GetTempPath(), "analyse-dca-jarvitel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossierPorte);
        // Les conversations de l'agent (Pont/HistoriqueJarvitel.cs) vont dans le dossier du banc, JAMAIS dans celles de l'utilisateur.
        Environment.SetEnvironmentVariable("RIGV3_ETAT", Path.Combine(dossierPorte, "accueil.json"));
        try
        {
            await CopieDeDevAsync(dev, agent, racine.FullName);
            await BaseJetableAsync(dev, agent, racine.FullName);
        }
        finally
        {
            OutilsJarvitelAnalyseDca.Serveur = () => ClientServeur.Actif;
            await SessionAgent.PreparerAsync(() => null, [], null);
            Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
            try { Directory.Delete(dossierPorte, recursive: true); } catch (IOException) { }
        }

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"VERT : {_ok} contrôles des outils de Jarvitel pour l'analyse des DCA"
            : $"ROUGE : {Echecs.Count} échec(s) sur {_ok + Echecs.Count} contrôles");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // ==============================================================================================================================
    // A. LE CATALOGUE
    // ==============================================================================================================================

    private static readonly (string Nom, bool Ecriture)[] Attendus =
        [("dca-a-traiter", false), ("dca-analyser", false), ("dca-examiner", false), ("dca-reclamer", true), ("dca-valider", true)];

    private static void Catalogue(string racine)
    {
        Titre("A. le catalogue de l'application : les cinq outils de l'analyse des DCA");
        var outils = CatalogueJarvitel.Recenser([typeof(PorteJarvitel).Assembly]);
        foreach (var (nom, ecriture) in Attendus)
            Exiger(outils.TryGetValue(nom, out var o) && o.Decrit.Ecriture == ecriture && o.Decrit.Description.Length > 40,
                   $"« {nom} » recensé, {(ecriture ? "écriture (deux temps : préparer, puis exécuter après le Confirmer)" : "lecture")}");
        var reclamer = outils.GetValueOrDefault("dca-reclamer")?.Decrit.Parametres ?? [];
        Exiger(new[] { "dossier", "flux", "codeMotif" }.All(n => reclamer.Any(p => p.Nom == n && p.Obligatoire))
               && reclamer.Any(p => p.Nom == "malgreAvertissements" && !p.Obligatoire),
               "dca-reclamer : dossier, flux et codeMotif obligatoires ; malgreAvertissements facultatif (faux par défaut)");
        var valider = outils.GetValueOrDefault("dca-valider")?.Decrit.Parametres ?? [];
        Exiger(valider.Count(p => p.Obligatoire) == 2 && valider.Any(p => p.Nom == "dateArrivee" && p.Type.StartsWith("date", StringComparison.Ordinal)),
               $"dca-valider : dossier et flux obligatoires, dateArrivee facultative ({string.Join(", ", valider.Select(p => p.Nom + (p.Obligatoire ? "*" : "")))})");

        var d = CatalogueGenere.Descripteur(OutilsJarvitelAnalyseDca.Ecran);
        var cles = d is null ? [] : d.Parties.SelectMany(p => p.Champs.Select(c => GesteEcran.Cle(p.Titre, c.Libelle))).ToHashSet(StringComparer.Ordinal);
        var absentes = OutilsJarvitelAnalyseDca.Cles.Where(c => !cles.Contains(c)).ToArray();
        Exiger(d is not null && absentes.Length == 0 && d.Groupes.Contains(OutilsJarvitelAnalyseDca.Demat) && d.Valider == OutilsJarvitelAnalyseDca.GesteValider,
               $"les {OutilsJarvitelAnalyseDca.Cles.Count} clés saisies par les outils sont celles du descripteur PROC_DCA (absentes : {string.Join(", ", absentes)})");

        var doc = File.ReadAllText(Path.Combine(racine, "docs", "jarvitel-mains.md"));
        var nonNommes = Attendus.Where(a => !doc.Contains($"`{a.Nom}`", StringComparison.Ordinal)).Select(a => a.Nom).ToArray();
        Exiger(nonNommes.Length == 0 && doc.Contains("## Analyse des dépôts de comptes", StringComparison.Ordinal),
               $"docs/jarvitel-mains.md nomme les cinq outils et a sa section « Analyse des dépôts de comptes » (absents : {string.Join(", ", nonNommes)})");
    }

    // ==============================================================================================================================
    // B. LA REGLE DU LOT 20 : LE GESTE VISE LE FLUX ANALYSE
    // ==============================================================================================================================

    private static void RegleDuLot20()
    {
        Titre("B. la règle du lot 20 : un geste ne part que sur le flux analysé");
        static FluxDcaDuDossier F(int flux, int demande, string etat, string? cloture) => new(flux, demande, etat, "INPI_DCA", cloture, DateTime.Today);
        var vieux = F(10, 100, "Q", "2025-12-31");
        var recent = F(11, 101, "Q", "2025-12-31");
        var autreExercice = F(12, 102, "Q", "2024-12-31");
        var valide = F(13, 103, "V", "2025-12-31");
        var reclame = F(14, 104, "N", "2023-12-31");

        var pourquoi = OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(vieux, [vieux, recent, autreExercice]);
        Exiger(pourquoi?.Contains("un flux plus récent du même exercice (n° 11", StringComparison.Ordinal) == true,
               $"un flux plus récent du même exercice attend : refus, le geste porterait sur lui (« {pourquoi} »)");
        Exiger(OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(recent, [vieux, recent, autreExercice]) is null,
               "jumeau : le plus récent du même exercice est bien celui que le geste vise");
        Exiger(OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(autreExercice, [vieux, recent, autreExercice]) is null,
               "un flux d'un autre exercice n'est pas gêné par les flux de l'exercice voisin");
        pourquoi = OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(valide, [valide]);
        Exiger(pourquoi?.Contains("est validée", StringComparison.Ordinal) == true, $"demande validée : refus (« {pourquoi} »)");
        Exiger(OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(reclame, [reclame]) is null, "jumeau : une demande réclamée (N) attend encore, le geste la vise");
        pourquoi = OutilsJarvitelAnalyseDca.PourquoiPasCeFlux(F(15, 105, "Q", null), [F(15, 105, "Q", null)]);
        Exiger(pourquoi?.Contains("ne déclare pas de date de clôture", StringComparison.Ordinal) == true, $"flux sans clôture : refus (« {pourquoi} »)");
        Exiger(OutilsJarvitelAnalyseDca.FluxVise([vieux, recent, valide], "2025-12-31")?.IdFlux == 11,
               "le flux visé par le geste : la demande qui attend la plus récente de cette clôture (EcrivainComptesAnnuels.DematAsync)");
    }

    // ==============================================================================================================================
    // C. LA COPIE DE DEV : LECTURES ET REFUS, RIEN D'ECRIT
    // ==============================================================================================================================

    private static async Task CopieDeDevAsync(DonneesDev dev, string agent, string racine)
    {
        Titre($"C. copie de dev ({dev.BaseV3}) : lectures et refus par la porte, rien d'écrit");
        var v3 = dev.Base(dev.BaseV3);
        var v2Avant = await InstantaneAsync(v3);
        await using var s = await Session.OuvrirAsync(dev.Base(dev.Commune), dev.Authentification, racine, agent, dev.Greffe);
        // Une copie de dev neuve n'a aucune analyse : le banc fait la sienne, par l'outil, et en attend la fin. Il comptait sur celle d'AnalyseDcaStockageCheck, qui
        // passe APRES lui dans tests.ps1 : six echecs sur une copie neuve (26/12/2026).
        if (await DerniereAnalyseAsync(v3, FluxValide) is not { Etat: "Finie" })
        {
            var premiere = await s.Lire("dca-analyser", $$"""{"flux":{{FluxValide}}}""");
            var limite = Stopwatch.StartNew();
            while (await DerniereAnalyseAsync(v3, FluxValide) is null or { Etat: "EnCours" } && limite.Elapsed < TimeSpan.FromMinutes(5)) await Task.Delay(1000);
            Exiger(await DerniereAnalyseAsync(v3, FluxValide) is { Etat: "Finie" },
                   $"copie de dev neuve : le flux {FluxValide} s'analyse par l'outil, jusqu'au bout ({limite.Elapsed.TotalSeconds:0} s ; {premiere.Code})");
        }
        var analysesAvant = await Valeur<int>(v3, "SELECT COUNT(*) FROM soc.AnalyseDepot;");

        var catalogue = await s.Appel(HttpMethod.Get, "outils");
        var publies = Tableau(catalogue.Corps, "outils").ToDictionary(o => Texte(o, "nom"), o => Vrai(o, "ecriture"));
        Exiger(catalogue.Code == 200 && Attendus.All(a => publies.TryGetValue(a.Nom, out var e) && e == a.Ecriture),
               $"GET /outils de la porte : les cinq outils dca-*, lecture ou écriture comme déclarés ({publies.Count} outils en tout)");

        // dca-a-traiter, le greffe : le nombre de la base, ou ce que la liste de l'ecran en montre.
        var enAttente = await Valeur<int>(v3, """
            SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'DCADEMAT' AND Etat NOT IN ('V', 'T', 'O', 'X');
            """);
        var greffe = await s.Lire("dca-a-traiter");
        var r = Resultat(greffe.Corps);
        Exiger(greffe.Code == 200 && Nombre(r, "total") == enAttente && Texte(r, "resume").Length > 20,
               $"dca-a-traiter (le greffe) : {Nombre(r, "total")} dépôt(s) qui attendent, comme la base ({enAttente}) — « {Texte(r, "resume")} »");
        // La liste de l'ecran est coupee a 200 lignes sur plus de 1 000, mais ce qui attend vient en tete : rien n'en est cache.
        Exiger(enAttente < 200 && !Texte(r, "resume").Contains("coupée", StringComparison.Ordinal),
               "la liste de l'écran coupée à son plafond ne cache aucun dépôt qui attend (ils viennent en tête) : le résumé ne le prétend pas");
        var sansFlux = Depots(r).Where(x => Nombre(x, "flux") < 0).ToList();
        Exiger(sansFlux.All(x => Texte(x, "analyse").StartsWith("flux non lu", StringComparison.Ordinal) && Texte(x, "suite").StartsWith("aucun geste", StringComparison.Ordinal)),
               $"une demande qui attend sans ligne edi.ComptesRecus (copie de dev réduite) : listée « flux non lu », aucun geste proposé ({sansFlux.Count})");

        // dca-a-traiter, un dossier : le flux 89220 et la synthese de sa derniere analyse, avec la version du moteur.
        var derniere = await DerniereAnalyseAsync(v3, FluxValide);
        var parNumero = await s.Lire("dca-a-traiter", $$"""{"dossier":"{{DossierValide}}"}""");
        var depot = Depots(Resultat(parNumero.Corps)).FirstOrDefault(x => Nombre(x, "flux") == FluxValide);
        Exiger(parNumero.Code == 200 && depot.ValueKind == JsonValueKind.Object && Nombre(depot, "demande") == 7080016
               && Texte(depot, "etatDemande") == "validée" && Texte(depot, "dossier") == DossierValide
               && Texte(depot, "analyse") == (derniere is null ? "pas encore analysé" : OutilsJarvitelAnalyseDca.LibelleSynthese(derniere.Value.Synthese))
               && Texte(depot, "version") == (derniere?.Version ?? "") && Texte(depot, "suite").StartsWith("aucun geste", StringComparison.Ordinal),
               $"dca-a-traiter {{dossier: {DossierValide}}} : flux {FluxValide}, demande validée, « {Texte(depot, "analyse")} » ({Texte(depot, "version")}, "
               + $"analyse n° {Nombre(depot, "idAnalyse")}) — suite : « {Texte(depot, "suite")} »");
        var parSiren = await s.Lire("dca-a-traiter", $$"""{"dossier":"{{SirenValide}}"}""");
        Exiger(parSiren.Code == 200 && Texte(Resultat(parSiren.Corps), "dossier") == DossierValide
               && Depots(Resultat(parSiren.Corps)).Any(x => Nombre(x, "flux") == FluxValide),
               $"dca-a-traiter {{dossier: SIREN {SirenValide}}} : le même dossier, le même flux");
        var inconnu = await s.Lire("dca-a-traiter", """{"dossier":"999999999999"}""");
        Exiger(inconnu.Code == 500 && Erreur(inconnu.Corps).Contains("dossier introuvable", StringComparison.Ordinal),
               $"un dossier inconnu : erreur de l'outil, dite (« {Erreur(inconnu.Corps)} »)");

        // dca-examiner : chaque controle, son verdict, sa preuve ; ce qui reste au greffier.
        var examen = await s.Lire("dca-examiner", $$"""{"flux":{{FluxValide}}}""");
        var e = Resultat(examen.Corps);
        if (derniere is { Resultats: { } json } d)
        {
            using var doc = JsonDocument.Parse(json);
            var enBase = doc.RootElement.EnumerateArray().ToList();
            var controles = Tableau(e, "controles").ToList();
            static bool APreuve(JsonElement c, string ou)
                => c.TryGetProperty("preuve", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty(ou, out var so)
                   && so.ValueKind == JsonValueKind.Object && ((so.TryGetProperty("champ", out var ch) && ch.ValueKind == JsonValueKind.String)
                                                               || (so.TryGetProperty("piece", out var pi) && pi.ValueKind == JsonValueKind.String));
            var sourcesBase = enBase.Count(c => APreuve(c, "deTrouve") || APreuve(c, "dAttendu"));
            var sourcesOutil = controles.Count(c => Texte(c, "deTrouve").Length > 0 || Texte(c, "dAttendu").Length > 0);
            var restent = enBase.Count(c => c.GetProperty("verdict").GetString() is "NonConforme" or "JeNeSaisPas");
            var surPiece = controles.FirstOrDefault(c => Texte(c, "deTrouve").Contains(", page ", StringComparison.Ordinal) && Texte(c, "deTrouve").Contains('«'));
            Exiger(examen.Code == 200 && Nombre(e, "idAnalyse") == d.Id && Texte(e, "synthese") == OutilsJarvitelAnalyseDca.LibelleSynthese(d.Synthese)
                   && Texte(e, "version") == d.Version && controles.Count == enBase.Count
                   && controles.All(c => Texte(c, "verdict") is "Conforme" or "Non conforme" or "Je ne sais pas" or "Sans objet"),
                   $"dca-examiner {{flux: {FluxValide}}} : analyse n° {d.Id} ({d.Version}) « {Texte(e, "synthese")} », {controles.Count} contrôles, chacun avec son verdict");
            Exiger(sourcesOutil == sourcesBase && sourcesBase > 0 && surPiece.ValueKind == JsonValueKind.Object,
                   $"… et SA PREUVE : {sourcesOutil} contrôles disent d'où vient leur valeur (champ de base ou pièce, page, phrase citée), comme en base ({sourcesBase}) ; "
                   + $"ex. « {Texte(surPiece, "libelle")} » : {Texte(surPiece, "deTrouve")}");
            Exiger(Tableau(e, "resteAuGreffier").Count() == restent && restent > 0
                   && Tableau(e, "resteAuGreffier").All(x => Texte(x, "pourquoi").Length > 10),
                   $"… ce qui reste au greffier et pourquoi : {restent} contrôle(s) non conformes ou « je ne sais pas », chacun avec sa raison");
        }
        else Exiger(false, $"la copie de dev n'a aucune analyse finie du flux {FluxValide} (attendue : celle du lot 4, AnalyseDcaStockageCheck)");

        // Un flux INPI que la copie de dev n'a jamais analyse : dca-examiner le dit, sans rien inventer.
        var autre = await DerniereAnalyseAsync(v3, FluxReclame);
        var inpi = await s.Lire("dca-examiner", $$"""{"flux":{{FluxReclame}}}""");
        var ri = Resultat(inpi.Corps);
        Exiger(inpi.Code == 200 && (autre is null
                   ? Texte(ri, "etat") == "pas encore analysé" && !Tableau(ri, "controles").Any() && Texte(ri, "resume").Contains("dca-analyser", StringComparison.Ordinal)
                   : Nombre(ri, "idAnalyse") == autre.Value.Id),
               $"dca-examiner {{flux: {FluxReclame}}} (flux INPI) : « {Texte(ri, "resume")} »");
        var absent = await s.Lire("dca-examiner", $$"""{"flux":{{FluxInconnu}}}""");
        Exiger(absent.Code == 500 && Erreur(absent.Corps).Contains("flux", StringComparison.OrdinalIgnoreCase),
               $"un flux inconnu : erreur de l'outil (« {Erreur(absent.Corps)} »)");

        // dca-analyser : l'analyse finie, de la version du serveur et a jour, est rendue sans doublon.
        var aJour = derniere is { Etat: "Finie" } x && x.Version == MoteurAnalyse.Version && Texte(e, "peremption") == "à jour";
        var analyser = await s.Lire("dca-analyser", $$"""{"flux":{{FluxValide}}}""");
        var ra = Resultat(analyser.Corps);
        var analysesApres = await Valeur<int>(v3, "SELECT COUNT(*) FROM soc.AnalyseDepot;");
        Exiger(analyser.Code == 200 && (aJour
                   ? Nombre(ra, "idAnalyse") == derniere!.Value.Id && !Vrai(ra, "nouvelle") && analysesApres == analysesAvant
                   : Nombre(ra, "idAnalyse") > (derniere?.Id ?? 0) && Vrai(ra, "nouvelle")),
               $"dca-analyser {{flux: {FluxValide}}} : {(aJour ? "l'analyse à jour est rendue telle quelle, aucune ligne de plus" : "analyse périmée ou d'une autre version : relancée")} "
               + $"(« {Texte(ra, "resume")} » ; soc.AnalyseDepot : {analysesAvant} → {analysesApres})");

        // dca-valider refuse hors « Prêt à valider » ; dca-reclamer refuse sans motif propose, et sur un flux d'un autre dossier. Aucune carte.
        var valider = await s.Agir("dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}}""");
        Exiger(valider.Code == 500 && Erreur(valider.Corps).Contains("pas « Prêt à valider »", StringComparison.Ordinal)
               && Erreur(valider.Corps).Contains("« à revoir »", StringComparison.Ordinal) && PorteJarvitel.EnAttente().Length == 0,
               $"dca-valider sur {FluxValide} « à revoir » : refusé avec la raison, aucune carte (« {Court(Erreur(valider.Corps))} »)");
        var reclamer = await s.Agir("dca-reclamer", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}},"codeMotif":"{{CodeMotif}}"}""");
        Exiger(reclamer.Code == 500 && Erreur(reclamer.Corps).Contains("aucun motif de réclamation", StringComparison.Ordinal) && PorteJarvitel.EnAttente().Length == 0,
               $"dca-reclamer sur {FluxValide} « à revoir » : refusé, l'analyse ne propose aucun motif (« {Court(Erreur(reclamer.Corps))} »)");
        var ailleurs = await s.Agir("dca-reclamer", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxReclame}},"codeMotif":"{{CodeMotif}}"}""");
        Exiger(ailleurs.Code == 500 && Erreur(ailleurs.Corps).Contains($"n'est pas un flux du dossier {DossierValide}", StringComparison.Ordinal),
               $"dca-reclamer avec le flux d'un AUTRE dossier : refusé (« {Court(Erreur(ailleurs.Corps))} »)");
        var parLire = await s.Lire("dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}}""");
        Exiger(parLire.Code == 400 && Texte(parLire.Corps, "motif") == MotifsPorteJarvitel.MauvaisUsage,
               "dca-valider appelé en lecture (« lire ») : refusé par la porte, il passe par « agir » et l'accord de l'agent");
        var champInconnu = await s.Agir("dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}},"forcer":true}""");
        Exiger(champInconnu.Code == 400 && Texte(champInconnu.Corps, "motif") == MotifsPorteJarvitel.Parametres,
               "un paramètre inconnu (« forcer ») : refusé, jamais ignoré en silence");

        var v2Apres = await InstantaneAsync(v3);
        var changees = Differences(v2Avant, v2Apres);
        Exiger(v2Avant.Count > 100 && changees.Count == 0,
               $"copie de dev : aucune table v2.* ni rec.* n'a bougé, ni soc.Journal ({v2Avant.Count} tables, nombre de lignes et somme de contrôle)"
               + (changees.Count == 0 ? "" : " -- CHANGÉES : " + string.Join(", ", changees.Take(10))));
    }

    // ==============================================================================================================================
    // D. UNE BASE JETABLE RESTAUREE DE LA COPIE DE DEV : LES ECRITURES, CONFIRMEES OU NON
    // ==============================================================================================================================

    private static async Task BaseJetableAsync(DonneesDev dev, string agent, string racine)
    {
        Titre("D. base jetable restaurée de la copie de dev : écritures préparées, refusées, confirmées");
        var chrono = Stopwatch.StartNew();
        await using var v3 = await BaseJetable.CreerAsync("AnalyseDcaJarvitel");
        await using var commune = await BaseJetable.CreerAsync("AnalyseDcaJarvitelCommune");
        await RestaurerAsync(dev.BaseV3, v3.Nom);
        var jouees = (await Migrateur.AppliquerAsync(v3.Connexion, Path.Combine(racine, "Base", "migrations"))).Jouees;
        await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
        if (jouees.Count > 0) Console.WriteLine($"   migrations jouées sur la base jetable (absentes de la copie de dev) : {string.Join(", ", jouees)}");
        // Le greffe 3801 du catalogue de cette commune est la base jetable ; sa base V2 n'existe pas : rien ne peut partir vers la copie V2.
        await Executer(commune.Connexion, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@c, N'RIG_DEV (base jetable du banc)', @s, 'rigv3_banc_sans_base_v2', @v3, 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@c", dev.Greffe), ("@s", dev.Serveur), ("@v3", v3.Nom));
        Console.WriteLine($"   base V3 de dev restaurée dans {v3.Nom}, commune {commune.Nom} ({chrono.Elapsed.TotalSeconds:0} s)");

        await using var s = await Session.OuvrirAsync(commune.Connexion, dev.Authentification, racine, agent, dev.Greffe);
        var nomAgent = SessionAgent.NomAgent;

        // Les deux flux INPI valides dans RIG_DEV, REMIS EN ATTENTE dans la base jetable : demande qualifiee, exercice de leur cloture non depose,
        // facture de leur validation detachee de la demande (EcritureFactures.FacturerDemandeAsync : une demande facturee ne l'est pas deux fois).
        var flux = new Dictionary<int, FluxDcaDuDossier>();
        var dossiers = new Dictionary<int, string>();
        foreach (var (id, dossier) in new (int, string?)[] { (FluxValide, DossierValide), (FluxReclame, null) })
        {
            var numero = dossier ?? await Valeur<string>(v3.Connexion, """
                SELECT s.NumeroGestion FROM edi.ComptesRecus m JOIN rcs.DemandeLiee d ON d.Id = m.IdDemande JOIN rcs.Dossier s ON s.Id = d.IdDossier
                WHERE m.Id = @f;
                """, ("@f", id));
            var lu = await AnalyseDca.FluxAsync(s.Client, dev.Greffe, numero);
            var f = lu.Valeur?.Flux.FirstOrDefault(x => x.IdFlux == id);
            if (f?.Cloture is null) { Exiger(false, $"le flux {id} du dossier {numero} et sa clôture se lisent ({lu.Mode} {lu.Message})"); return; }
            flux[id] = f;
            dossiers[id] = lu.Valeur!.NumeroGestion;
            await Executer(v3.Connexion, """
                UPDATE rcs.Demande SET Etat = 'Q' WHERE Id = @d;
                UPDATE fac.Facture SET NumeroDemande = CONCAT('BANC-', NumeroDemande)
                WHERE NumeroDemande = (SELECT NumeroDemande FROM rcs.DemandeLiee WHERE Id = @d);
                UPDATE rcs.Exercice SET EstDepose = 0
                WHERE IdDossier = (SELECT IdDossier FROM rcs.DemandeLiee WHERE Id = @d) AND CONVERT(date, DateCloture) = @c;
                """, ("@d", f.IdDemande), ("@c", DateTime.Parse(f.Cloture, System.Globalization.CultureInfo.InvariantCulture)));
            Console.WriteLine($"   flux {id} (dossier {numero}, demande {f.IdDemande}, clôture {f.Cloture}) remis en attente dans la base jetable");
        }

        // dca-a-traiter : les deux depots remis en attente, en plus de ceux qui attendaient deja dans la copie de dev.
        var enAttente = await Valeur<int>(v3.Connexion, """
            SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'DCADEMAT' AND Etat NOT IN ('V', 'T', 'O', 'X');
            """);
        var liste = await s.Lire("dca-a-traiter");
        var r = Resultat(liste.Corps);
        var remis = Depots(r).Where(x => Nombre(x, "flux") is FluxValide or FluxReclame).ToList();
        Exiger(liste.Code == 200 && Nombre(r, "total") == enAttente && remis.Count == 2
               && remis.All(x => Texte(x, "etatDemande") == "qualifiée" && Texte(x, "dossier").Length > 0
                                 && (Texte(x, "version") == MoteurAnalyse.Version || Texte(x, "analyse") == "pas encore analysé"))
               && remis.Any(x => Nombre(x, "flux") == FluxValide && Texte(x, "analyse") == "à revoir" && Texte(x, "suite").StartsWith("dca-examiner", StringComparison.Ordinal)),
               $"dca-a-traiter (le greffe) : {Nombre(r, "total")} dépôt(s) attendent comme la base ({enAttente}), dont les 2 remis en attente, avec leur dossier, leur synthèse "
               + $"et l'outil suivant — « {Texte(r, "resume")} »");

        // dca-valider sur un depot qui ATTEND, analyse « à revoir » (celle de la copie de dev) : refuse avec la raison.
        var revoir = await DerniereAnalyseAsync(v3.Connexion, FluxValide);
        var refus = await s.Agir("dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}}""");
        Exiger(revoir?.Synthese == "AReviser" && refus.Code == 500 && Erreur(refus.Corps).Contains("pas « Prêt à valider »", StringComparison.Ordinal)
               && Erreur(refus.Corps).Contains("restent au greffier", StringComparison.Ordinal) && PorteJarvitel.EnAttente().Length == 0,
               $"dca-valider sur {FluxValide} qui attend, analyse n° {revoir?.Id} « à revoir » : refusé, aucune carte (« {Court(Erreur(refus.Corps))} »)");

        // dca-analyser : une analyse REELLE du flux 89210 (le moteur du serveur, pieces du partage de RIG_DEV, porte IA fermee).
        var v2AvantAnalyse = await InstantaneAsync(v3.Connexion);
        var analyse = await s.Lire("dca-analyser", $$"""{"flux":{{FluxReclame}},"relancer":true}""");
        var ra = Resultat(analyse.Corps);
        var idReelle = Nombre(ra, "idAnalyse");
        var fin = Stopwatch.StartNew();
        var examen = ra;
        while (Texte(examen, "etat") == "en cours" && fin.Elapsed < TimeSpan.FromMinutes(5))
        {
            await Task.Delay(2000);
            examen = Resultat((await s.Lire("dca-examiner", $$"""{"flux":{{FluxReclame}}}""")).Corps);
        }
        Exiger(analyse.Code == 200 && Vrai(ra, "nouvelle") && Texte(ra, "version") == MoteurAnalyse.Version && Texte(ra, "lanceePar") == agent
               && Nombre(examen, "idAnalyse") == idReelle && Texte(examen, "etat") is "finie" or "impossible",
               $"dca-analyser {{flux: {FluxReclame}, relancer}} : analyse réelle n° {idReelle} ({Texte(ra, "version")}, lancée par {Texte(ra, "lanceePar")}) — « {Texte(examen, "resume")} »");
        var v2ApresAnalyse = await InstantaneAsync(v3.Connexion);
        var parAnalyse = Differences(v2AvantAnalyse, v2ApresAnalyse);
        Exiger(parAnalyse.Count == 0, $"l'analyse n'a rien écrit dans v2.*, rec.* ni soc.Journal (seulement soc.AnalyseDepot){(parAnalyse.Count == 0 ? "" : " -- " + string.Join(", ", parAnalyse))}");

        // Les analyses FABRIQUEES par le banc : « Prêt à valider » pour 89220, « À réclamer » pour 89210 (empreintes du flux et des pieces du
        // moment : a jour).
        var options = s.App.Services.GetRequiredService<OptionsPieces>();
        var pret = await FabriquerAsync(v3.Connexion, options, dev.Greffe, FluxValide, "PretAValider", null, agent);
        var texte = "Objet : dépôt des comptes annuels (essai du banc AnalyseDcaJarvitelCheck)\n\nMadame, Monsieur,\n\n"
                    + "Votre dépôt ne peut pas être validé en l'état, pour le(s) motif(s) suivant(s) :\n- Les comptes ne sont pas signés.";
        var aReclamer = await FabriquerAsync(v3.Connexion, options, dev.Greffe, FluxReclame, "AReclamer", texte, agent);
        if (pret is null || aReclamer is null) return;

        // Un refus des CONTROLES DE RIG V2 (le « Vérifier » du geste) : la copie de dev est reduite (465 articles sur ceux de RIG_DEV) et n'a
        // aucun des tarifs d'un DCA de l'INPI. L'outil le dit avec le motif de RIG v2, sans carte ; le banc pose alors ces tarifs (prix d'essai)
        // dans la SEULE base jetable, comme les jeux de tests/EcransGeneresBaseCheck posent les leurs.
        var corpsV = $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}""";
        var essai = await s.Agir("dca-valider", corpsV + "}");
        if (essai.Code == 202) PorteJarvitel.Decider(Texte(essai.Corps, "id"), false);
        else if (Erreur(essai.Corps).Contains("Aucun article à facturer", StringComparison.Ordinal))
        {
            Exiger(Erreur(essai.Corps).StartsWith("dca-valider refusé par les contrôles de RIG v2, rien n'est écrit", StringComparison.Ordinal)
                   && Erreur(essai.Corps).Contains("Facturation › Articles", StringComparison.Ordinal) && PorteJarvitel.EnAttente().Length == 0,
                   $"un refus des contrôles de RIG v2 au « Vérifier » : erreur de l'outil avec le motif et le champ, aucune carte (« {Court(Erreur(essai.Corps))} »)");
            var poses = await Valeur<int>(v3.Connexion, """
                INSERT INTO fac.Article (CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, CreeLe, IdCompte, IdGroupeArticle, EstHuissier, EstRegroupeEnFacture)
                SELECT c.Code, LEFT('Tarif du banc', COL_LENGTH('fac.Article', 'Libelle')), 10.00, 'PR', '2000-01-01', 'A', SYSDATETIME(),
                       a.IdCompte, a.IdGroupeArticle, a.EstHuissier, a.EstRegroupeEnFacture
                FROM (VALUES ('21-DCADEMAT'), ('21-50'), ('21-2'), ('21-141'), ('835'), ('801')) AS c (Code)
                CROSS JOIN (SELECT TOP (1) * FROM fac.Article WHERE Statut = 'A' AND TypeArticle = 'PR' ORDER BY Id DESC) AS a
                WHERE NOT EXISTS (SELECT 1 FROM fac.Article AS x WHERE x.CodeArticle = c.Code AND x.Statut = 'A');
                SELECT @@ROWCOUNT;
                """);
            Console.WriteLine($"   {poses} tarif(s) d'essai posé(s) dans la base jetable (21-DCADEMAT, 21-50, 21-2, 21-141, 835, 801)");
        }
        else Exiger(false, $"dca-valider sur l'analyse « Prêt à valider » : carte ou refus des tarifs attendus, pas « {Court(Erreur(essai.Corps))} »");

        // dca-valider : la carte, rien d'ecrit tant que l'agent n'a pas confirme ; refusee, rien ; confirmee, la demande de CE flux est validee.
        var avant = await InstantaneAsync(v3.Connexion);
        var journalAvant = await Valeur<long>(v3.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal;");
        var (carte, malgreV) = await PreparerAsync(s, "dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}""");
        var lignes = Lignes(carte.Corps);
        Exiger(carte.Code == 202 && Texte(carte.Corps, "statut") == "en-attente"
               && lignes.Any(l => l.Contains($"flux n° {FluxValide}", StringComparison.Ordinal) && l.Contains($"demande n° {flux[FluxValide].IdDemande}", StringComparison.Ordinal))
               && lignes.Any(l => l.StartsWith($"Analyse n° {pret}", StringComparison.Ordinal) && l.Contains("Prêt à valider", StringComparison.Ordinal))
               && lignes.Any(l => l.StartsWith("Contrôles de RIG v2 vérifiés", StringComparison.Ordinal))
               && Texte(carte.Corps, "resume").Contains($"au nom de {nomAgent}", StringComparison.Ordinal),
               $"dca-valider sur {FluxValide}, analyse n° {pret} « Prêt à valider » : la carte vise le flux analysé et sa demande{(malgreV ? " (avertissements acceptés)" : "")} — "
               + (carte.Code == 202 ? $"« {Texte(carte.Corps, "resume")} »" : $"pas de carte ({carte.Code}) : « {Erreur(carte.Corps)} »"));
        Exiger(Differences(avant, await InstantaneAsync(v3.Connexion)).Count == 0 && PorteJarvitel.EnAttente().Length == 1,
               "la carte attend l'agent : RIEN n'est écrit (v2.*, rec.*, soc.Journal inchangés)");
        var idRefuse = Texte(carte.Corps, "id");
        Exiger(PorteJarvitel.Decider(idRefuse, false), "l'agent refuse la carte");
        var refusee = await s.Fin(idRefuse);
        Exiger(Texte(refusee, "statut") == "refuse" && Differences(avant, await InstantaneAsync(v3.Connexion)).Count == 0,
               $"refusée : « {Texte(refusee, "raison")} », rien n'est écrit");

        (carte, _) = await PreparerAsync(s, "dca-valider", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}}""", malgreV);
        var idConfirme = Texte(carte.Corps, "id");
        Exiger(carte.Code == 202 && PorteJarvitel.Decider(idConfirme, true), "préparée de nouveau, l'agent confirme");
        var executee = await s.Fin(idConfirme);
        var etatValide = await Valeur<string>(v3.Connexion, "SELECT Etat FROM rcs.DemandeLiee WHERE Id = @d;", ("@d", flux[FluxValide].IdDemande));
        var res = executee.TryGetProperty("resultat", out var rv) && rv.ValueKind == JsonValueKind.Object ? rv : default;
        Exiger(Texte(executee, "statut") == "execute" && etatValide == "V" && Nombre(res, "flux") == FluxValide && Nombre(res, "demande") == flux[FluxValide].IdDemande,
               $"confirmée : « Valider le dépôt » écrit sur la demande {flux[FluxValide].IdDemande} du flux {FluxValide} (état {etatValide}) — "
               + $"« {(res.ValueKind == JsonValueKind.Object ? Texte(res, "message") : Texte(executee, "erreur"))} »");
        var traces = await Lignes(v3.Connexion, "SELECT CONCAT(Agent, '|', ISNULL(Jarvitel, '-')) FROM soc.Journal WHERE Id > @id ORDER BY Id;", ("@id", journalAvant));
        Exiger(traces.Count > 0 && traces.All(t => t == $"{nomAgent}|{Fil}"),
               $"chaque ligne du journal des gestes de cette validation dit l'agent ET « par Jarvitel » ({traces.Count} ligne(s) : {string.Join(", ", traces.Distinct())})");

        // dca-reclamer : la carte sur le flux analyse 89210, rien d'ecrit avant le Confirmer, puis la reclamation sur la demande de CE flux.
        avant = await InstantaneAsync(v3.Connexion);
        journalAvant = await Valeur<long>(v3.Connexion, "SELECT ISNULL(MAX(Id), 0) FROM soc.Journal;");
        var dossierR = dossiers[FluxReclame];
        var corpsR = $$"""{"dossier":"{{dossierR}}","flux":{{FluxReclame}},"codeMotif":"{{CodeMotif}}" """.TrimEnd();
        var (carteR, malgreR) = await PreparerAsync(s, "dca-reclamer", corpsR);
        lignes = Lignes(carteR.Corps);
        Exiger(carteR.Code == 202
               && lignes.Any(l => l.Contains($"flux n° {FluxReclame}", StringComparison.Ordinal) && l.Contains($"demande n° {flux[FluxReclame].IdDemande}", StringComparison.Ordinal)
                                  && l.Contains("le flux analysé", StringComparison.Ordinal))
               && lignes.Any(l => l.StartsWith($"Analyse n° {aReclamer}", StringComparison.Ordinal) && l.Contains("Les comptes ne sont pas signés", StringComparison.Ordinal))
               && lignes.Any(l => l.StartsWith($"Code du motif : {CodeMotif}", StringComparison.Ordinal))
               && lignes.Any(l => l.Contains("Votre dépôt ne peut pas être validé en l'état", StringComparison.Ordinal)),
               $"dca-reclamer sur {FluxReclame} : la carte vise le flux analysé et sa demande {flux[FluxReclame].IdDemande}, avec les motifs proposés et le code {CodeMotif}"
               + $"{(malgreR ? " (avertissements acceptés)" : "")} — « {Texte(carteR.Corps, "resume")} »");
        Exiger(Differences(avant, await InstantaneAsync(v3.Connexion)).Count == 0, "la carte attend l'agent : RIEN n'est écrit");

        // Lot 22 du plan-d1e0a60a : le geste prepare porte le flux ANALYSE jusqu'au serveur (comme « Réclamer avec ces motifs » du panneau) ;
        // le meme geste, sa date de cloture changee, retrouverait un autre depot (ou aucun) : le serveur le refuse avec la raison, en
        // « Vérifier » comme a l'execution (EcrivainComptesAnnuels.FluxAnalyseAsync), et rien n'est ecrit.
        var planR = await OutilsJarvitelAnalyseDca.PreparerReclamationAsync(s.Client, dev.Greffe,
            new ParametresDcaReclamer(dossierR, FluxReclame, CodeMotif, MalgreAvertissements: malgreR));
        var gesteR = OutilsJarvitelAnalyseDca.GesteDuPlan(planR);
        var clotureR = DateTime.Parse(flux[FluxReclame].Cloture!, System.Globalization.CultureInfo.InvariantCulture);
        List<string> bouge = [];
        var autreDate = clotureR.AddYears(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var changee = gesteR is null ? null : await EcranGenere.GesteAsync(s.Client, dev.Greffe, OutilsJarvitelAnalyseDca.Ecran, OutilsJarvitelAnalyseDca.Demat,
            gesteR with { Valeurs = new Dictionary<string, string>(gesteR.Valeurs) { [OutilsJarvitelAnalyseDca.Cloture] = autreDate }, Verifier = true });
        var raison = $"Les motifs préremplis viennent de l'analyse du flux {FluxReclame}, exercice clos le {clotureR:dd/MM/yyyy} : ce n'est pas le dépôt saisi";
        Exiger(gesteR?.Valeurs.GetValueOrDefault(OutilsJarvitelAnalyseDca.FluxAnalyse) == FluxReclame.ToString(System.Globalization.CultureInfo.InvariantCulture)
               && changee is { Fait: false, ControlesPasses: false } && changee.Message.StartsWith(raison, StringComparison.Ordinal)
               && changee.Erreurs.Any(e => e.Champ == OutilsJarvitelAnalyseDca.FluxAnalyse)
               && (bouge = Differences(avant, await InstantaneAsync(v3.Connexion))).Count == 0,
               $"dca-reclamer porte le flux analysé {FluxReclame} jusqu'au geste ({gesteR?.Valeurs.GetValueOrDefault(OutilsJarvitelAnalyseDca.FluxAnalyse) ?? "absent"}) ; "
               + $"sa clôture changée pour le {autreDate}, le serveur refuse avec la raison, rien n'est écrit (« {Court(changee?.Message ?? "aucun geste préparé")} »){(bouge.Count == 0 ? "" : " ; a bougé : " + string.Join(", ", bouge))}");

        Exiger(PorteJarvitel.Decider(Texte(carteR.Corps, "id"), false) && Texte(await s.Fin(Texte(carteR.Corps, "id")), "statut") == "refuse"
               && Differences(avant, await InstantaneAsync(v3.Connexion)).Count == 0,
               "l'agent refuse : rien n'est écrit");
        (carteR, _) = await PreparerAsync(s, "dca-reclamer", corpsR, malgreR);
        Exiger(carteR.Code == 202 && PorteJarvitel.Decider(Texte(carteR.Corps, "id"), true), "préparée de nouveau, l'agent confirme");
        var executeeR = await s.Fin(Texte(carteR.Corps, "id"));
        var etatR = await Valeur<string>(v3.Connexion, "SELECT Etat FROM rcs.DemandeLiee WHERE Id = @d;", ("@d", flux[FluxReclame].IdDemande));
        var motifs = await Lignes(v3.Connexion, """
            SELECT CONCAT(m.Motif, '|', m.Texte) FROM rcs.ReclamationMotif AS m
            JOIN rcs.Reclamation AS e ON e.Id = m.IdReclamation WHERE e.IdDemande = @d ORDER BY m.Id DESC;
            """, ("@d", flux[FluxReclame].IdDemande));
        var etatAutre = await Valeur<string>(v3.Connexion, "SELECT Etat FROM rcs.DemandeLiee WHERE Id = @d;", ("@d", flux[FluxValide].IdDemande));
        Exiger(Texte(executeeR, "statut") == "execute" && etatR == "N" && motifs.FirstOrDefault() == $"{CodeMotif}|{texte}" && etatAutre == "V",
               $"confirmée : la demande {flux[FluxReclame].IdDemande} du flux {FluxReclame} est réclamée (état {etatR}), motif {CodeMotif} = le texte proposé ; "
               + $"la demande de {FluxValide} n'a pas bougé (état {etatAutre}){(Texte(executeeR, "erreur") is { Length: > 0 } er ? " — " + er : "")}");
        traces = await Lignes(v3.Connexion, "SELECT CONCAT(Agent, '|', ISNULL(Jarvitel, '-')) FROM soc.Journal WHERE Id > @id ORDER BY Id;", ("@id", journalAvant));
        Exiger(traces.Count > 0 && traces.All(t => t == $"{nomAgent}|{Fil}"),
               $"la réclamation se lit « par Jarvitel » au journal des gestes ({traces.Count} ligne(s) : {string.Join(", ", traces.Distinct())})");
        var ecritures = HistoriqueJarvitel.Lister().SingleOrDefault(x => x.Fil == Fil)?.Messages.Count(m => m.De == MessageEchange.Ecriture) ?? 0;
        Exiger(ecritures == 2, $"les 2 écritures confirmées sont notées dans la conversation du fil {Fil} (les refusées n'y sont pas) : {ecritures}");

        // La regle du lot 20 de bout en bout : une analyse « À réclamer » du flux 89220, desormais VALIDE, ne part pas sur un autre depot.
        await FabriquerAsync(v3.Connexion, options, dev.Greffe, FluxValide, "AReclamer", texte, agent);
        var surValide = await s.Agir("dca-reclamer", $$"""{"dossier":"{{DossierValide}}","flux":{{FluxValide}},"codeMotif":"{{CodeMotif}}"}""");
        Exiger(surValide.Code == 500 && Erreur(surValide.Corps).Contains("est validée", StringComparison.Ordinal) && PorteJarvitel.EnAttente().Length == 0,
               $"dca-reclamer sur {FluxValide} validé, analyse « À réclamer » : refusé par la règle du lot 20, aucune carte ({surValide.Code} « {Court(Erreur(surValide.Corps))} »)");
        Console.WriteLine($"   (base jetable : {chrono.Elapsed.TotalSeconds:0} s)");
    }

    /// <summary>Prepare un outil d'ecriture ; si RIG v2 ne refuse que par ses AVERTISSEMENTS (l'outil le dit), le banc le constate et redemande
    /// avec « malgreAvertissements », comme le greffier qui les accepte.</summary>
    private static async Task<((int Code, JsonElement Corps) Reponse, bool Malgre)> PreparerAsync(Session s, string outil, string corps, bool malgre = false)
    {
        string Avec(bool m) => corps.TrimEnd().TrimEnd('}') + (m ? ",\"malgreAvertissements\":true}" : "}");
        var r = await s.Agir(outil, Avec(malgre));
        if (malgre || r.Code != 500 || !Erreur(r.Corps).Contains("malgreAvertissements", StringComparison.Ordinal)) return (r, malgre);
        Exiger(PorteJarvitel.EnAttente().Length == 0, $"{outil} : avertissements de RIG v2, aucune carte sans l'accord du greffier (« {Court(Erreur(r.Corps))} »)");
        return (await s.Agir(outil, Avec(true)), true);
    }

    /// <summary>Une analyse FABRIQUEE par le banc dans la base jetable (jamais dans la copie de dev) : finie, de la version du serveur, aux
    /// empreintes du flux et des pieces du moment (donc a jour), avec la synthese voulue ; son id, null si les pieces ne se verifient pas.</summary>
    private static async Task<int?> FabriquerAsync(string v3, OptionsPieces options, string greffe, int flux, string synthese, string? texte, string agent)
    {
        string? empreinte;
        await using (var cn = new SqlConnection(v3))
        {
            await cn.OpenAsync();
            empreinte = await StockageAnalyses.EmpreinteFluxAsync(cn, flux, CancellationToken.None);
        }
        var (pieces, nonVerifiees) = StockageAnalyses.EtatDesPieces(options, greffe, flux);
        if (empreinte is null || nonVerifiees is not null)
        {
            Exiger(false, $"empreintes du flux {flux} lisibles pour fabriquer son analyse ({nonVerifiees ?? "flux introuvable"})");
            return null;
        }
        var resultats = synthese == "AReclamer"
            ? """[{"id":"presence_signature","libelle":"Comptes signés","theme":"Signature","verdict":"NonConforme","preuve":{"trouve":"aucune signature","deTrouve":{"piece":"PJ1.pdf","page":1,"phrase":"BILAN"},"attendu":"une signature","dAttendu":{"champ":"edi.ComptesRecus"}},"raison":"essai du banc","motifReclamation":"Les comptes ne sont pas signés.","etage":1}]"""
            : """[{"id":"presence_bilan","libelle":"Bilan présent","theme":"Cohérence des pièces","verdict":"Conforme","preuve":{"trouve":"bilan","deTrouve":{"piece":"PJ1.pdf","page":1,"phrase":"BILAN"},"attendu":"un bilan","dAttendu":{"champ":"edi.ComptesRecus.NomFichier"}},"raison":"essai du banc","motifReclamation":null,"etage":1}]""";
        var id = await Valeur<int>(v3, """
            INSERT INTO soc.AnalyseDepot (IdFlux, VersionMoteur, EmpreinteFlux, EmpreintePieces, Etat, Synthese, TexteReclamation, Resultats, LanceePar, FinLe)
            OUTPUT INSERTED.Id VALUES (@f, @v, @ef, @ep, 'Finie', @s, @t, @r, @a, SYSDATETIME());
            """, ("@f", flux), ("@v", MoteurAnalyse.Version), ("@ef", empreinte), ("@ep", pieces), ("@s", synthese), ("@t", (object?)texte ?? DBNull.Value),
            ("@r", resultats), ("@a", agent));
        Console.WriteLine($"   analyse n° {id} fabriquée par le banc pour le flux {flux} : {synthese} (base jetable)");
        return id;
    }

    // ==============================================================================================================================
    // LA PORTE ET LE SERVEUR
    // ==============================================================================================================================

    /// <summary>Le vrai serveur en memoire (sur une commune donnee), le client de l'agent, sa session ouverte sur le greffe comme au lancement de
    /// l'application, et la VRAIE porte de Jarvitel avec le catalogue de l'APPLICATION.</summary>
    private sealed class Session : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required ClientServeur Client { get; init; }
        public required PorteJarvitel Porte { get; init; }

        public static async Task<Session> OuvrirAsync(string commune, string authentification, string racine, string agent, string greffe)
        {
            var app = ServeurRig.Construire(["--environment", "Development"], s =>
            {
                s.WebHost.UseTestServer();
                s.Logging.SetMinimumLevel(LogLevel.Warning);
                s.Configuration["ConnectionStrings:" + BaseRig.NomConnexion] = commune;
                s.Configuration[CatalogueGreffes.CleAuthentification] = authentification;
                s.Configuration[RigV3.Serveur.Socle.EcransMain.AutomateCommandesWeb.CleMinutes] = "1440";   // l'automate des commandes web ecrivait au milieu d'un « rien n'est ecrit » (01/01/2027)
                s.Configuration.AddJsonFile(Path.Combine(racine, "Serveur", "appsettings.Development.json"), optional: false);
            });
            await app.StartAsync();
            Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, agent);
            ClientServeur client;
            try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
            finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
            var ouverture = await SessionAgent.PreparerAsync(() => client, ["/g" + greffe], greffe);
            Exiger(ouverture.Identite is { Admis: true } && SessionAgent.CodeGreffe == greffe && SessionAgent.NomAgent is { Length: > 0 },
                   $"l'agent {agent} est ouvert sur le greffe {greffe}, comme au lancement de l'application ({SessionAgent.NomAgent})");
            OutilsJarvitelAnalyseDca.Serveur = () => client;
            var porte = PorteJarvitel.Ouvrir(new OptionsPorteJarvitel { Conversations = HistoriqueJarvitel.NoterEcriture });
            return new Session { App = app, Client = client, Porte = porte };
        }

        /// <summary>Un appel au coeur des mains, tel que le serveur le remet pour rig.mjs : la commande, l'outil ou la demande, les parametres,
        /// et le fil de l'echange (AUTOWIN_CONVERSATION_ID du tour d'Autowin).</summary>
        public async Task<(int Code, JsonElement Corps)> Appel(HttpMethod methode, string chemin, string? corps = null)
        {
            var (commande, nom) = chemin.Split('/', 2) is [var c, var n] ? (c, n) : (chemin, (string?)null);
            var reponse = await Porte.TraiterAsync(commande, nom, corps, Fil);
            using var document = JsonDocument.Parse(reponse.Corps);
            return (reponse.Code, document.RootElement.Clone());
        }

        public Task<(int Code, JsonElement Corps)> Lire(string outil, string corps = "{}") => Appel(HttpMethod.Post, "lire/" + outil, corps);

        public Task<(int Code, JsonElement Corps)> Agir(string outil, string corps) => Appel(HttpMethod.Post, "agir/" + outil, corps);

        /// <summary>L'etat d'une demande d'ecriture, relu jusqu'a ce qu'elle ne soit plus en attente ni en cours.</summary>
        public async Task<JsonElement> Fin(string id)
        {
            var chrono = Stopwatch.StartNew();
            JsonElement e;
            while (Texte(e = (await Appel(HttpMethod.Get, $"demande/{id}")).Corps, "statut") is "en-attente" or "en-cours" && chrono.Elapsed < TimeSpan.FromMinutes(2))
                await Task.Delay(100);
            return e;
        }

        public async ValueTask DisposeAsync()
        {
            await Porte.DisposeAsync();
            OutilsJarvitelAnalyseDca.Serveur = () => ClientServeur.Actif;
            await App.StopAsync();
            await App.DisposeAsync();
        }
    }

    // ==============================================================================================================================
    // OUTILS
    // ==============================================================================================================================

    private static JsonElement Resultat(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("resultat", out var v) ? v : default;

    private static IEnumerable<JsonElement> Depots(JsonElement r) => Tableau(r, "depots");

    private static IEnumerable<JsonElement> Tableau(JsonElement e, string nom)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var d) && d.ValueKind == JsonValueKind.Array ? d.EnumerateArray() : [];

    private static bool Vrai(JsonElement e, string nom)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.True;

    private static string Texte(JsonElement e, string nom)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static int Nombre(JsonElement e, string nom)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : -1;

    private static string Erreur(JsonElement e) => Texte(e, "erreur");

    private static string[] Lignes(JsonElement e)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("lignes", out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Select(x => x.GetString() ?? "")] : [];

    private static string Court(string s) => s.Length <= 220 ? s : s[..220] + "…";

    private readonly record struct AnalyseLue(int Id, string Version, string Etat, string? Synthese, string? Resultats);

    private static async Task<AnalyseLue?> DerniereAnalyseAsync(string chaine, int flux)
    {
        var l = await LignesBrutes(chaine, "SELECT TOP (1) Id, VersionMoteur, Etat, Synthese, Resultats FROM soc.AnalyseDepot WHERE IdFlux = @f ORDER BY Id DESC;", ("@f", flux));
        return l.Count == 0 ? null : new AnalyseLue((int)l[0][0]!, (string)l[0][1]!, (string)l[0][2]!, l[0][3] as string, l[0][4] as string);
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
        return admis.Count > 0 ? admis[0] : throw new InvalidOperationException("aucun agent admis dans la copie de dev, hors celui de l'utilisateur");
    }

    /// <summary>
    /// Chaque table v2.* et rec.* (nombre de lignes et somme de controle) et soc.Journal : ce qu'un geste ecrirait. soc.AnalyseDepot n'y est pas :
    /// c'est la table que l'analyse a le droit d'ecrire.
    /// </summary>
    private static async Task<Dictionary<string, (long Lignes, int? Somme)>> InstantaneAsync(string chaine)
    {
        var tables = await Lignes(chaine, """
            SELECT s.name + '.' + t.name FROM sys.tables AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE s.name IN ('v2', 'rec') OR (s.name = 'soc' AND t.name = 'Journal') ORDER BY 1;
            """);
        var etat = new Dictionary<string, (long, int?)>(StringComparer.OrdinalIgnoreCase);
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        foreach (var t in tables)
        {
            var nom = string.Join('.', t.Split('.').Select(p => $"[{p.Replace("]", "]]")}]"));
            try
            {
                await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM {nom};", cn) { CommandTimeout = 300 };
                await using var r = await cmd.ExecuteReaderAsync();
                await r.ReadAsync();
                etat[t] = (r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt32(1));
            }
            catch (SqlException)
            {
                // Une table sans colonne comparable (BINARY_CHECKSUM) : son nombre de lignes seul.
                await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*) FROM {nom};", cn) { CommandTimeout = 300 };
                etat[t] = ((long)(await cmd.ExecuteScalarAsync())!, null);
            }
        }
        return etat;
    }

    private static List<string> Differences(Dictionary<string, (long Lignes, int? Somme)> avant, Dictionary<string, (long Lignes, int? Somme)> apres)
        => [.. avant.Keys.Union(apres.Keys).Where(t => !avant.TryGetValue(t, out var a) || !apres.TryGetValue(t, out var b) || a != b).Order()];

    /// <summary>La base V3 de dev restauree dans la base jetable <paramref name="cible"/> (sauvegarde COPY_ONLY : la chaine de sauvegarde de la
    /// copie de dev ne bouge pas ; la copie elle-meme n'est que lue). Comme tests/EcransMainBaseCheck/VolumeLectures.cs.</summary>
    private static async Task RestaurerAsync(string source, string cible)
    {
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "master" }.ConnectionString);
        await master.OpenAsync();
        async Task<string> Propriete(string nom) => (string)(await new SqlCommand($"SELECT CONVERT(nvarchar(400), SERVERPROPERTY('{nom}'))", master).ExecuteScalarAsync())!;
        static string Joindre(string dossier, string fichier) => dossier.Contains('/') ? dossier.TrimEnd('/') + "/" + fichier : dossier.TrimEnd('\\') + "\\" + fichier;
        var sauvegarde = Joindre(await Propriete("InstanceDefaultBackupPath"), $"{cible}.bak");
        var donnees = await Propriete("InstanceDefaultDataPath");
        await ExecuterMaster(master, $"BACKUP DATABASE [{source}] TO DISK = N'{sauvegarde}' WITH COPY_ONLY, INIT, FORMAT, COMPRESSION;");
        var fichiers = new List<(string Logique, string Type)>();
        await using (var r = await new SqlCommand($"RESTORE FILELISTONLY FROM DISK = N'{sauvegarde}';", master) { CommandTimeout = 0 }.ExecuteReaderAsync())
            while (await r.ReadAsync()) fichiers.Add(((string)r["LogicalName"], (string)r["Type"]));
        var deplacements = string.Join(", ", fichiers.Select((f, i) => $"MOVE N'{f.Logique.Replace("'", "''")}' TO N'{Joindre(donnees, $"{cible}_{i}.{(f.Type == "L" ? "ldf" : "mdf")}")}'"));
        await ExecuterMaster(master, $"ALTER DATABASE [{cible}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                                     $"RESTORE DATABASE [{cible}] FROM DISK = N'{sauvegarde}' WITH REPLACE, {deplacements}; " +
                                     $"ALTER DATABASE [{cible}] SET MULTI_USER; ALTER DATABASE [{cible}] SET RECOVERY SIMPLE; ALTER DATABASE [{cible}] SET DELAYED_DURABILITY = FORCED; ALTER DATABASE [{cible}] SET QUERY_STORE = OFF;");
        try { await ExecuterMaster(master, $"EXEC master.sys.xp_delete_files N'{sauvegarde}';"); }
        catch (SqlException e) { Console.WriteLine($"   (sauvegarde {sauvegarde} non supprimée : {e.Message})"); }
        SqlConnection.ClearAllPools();
    }

    private static async Task ExecuterMaster(SqlConnection master, string sql)
    {
        await using var cmd = new SqlCommand(sql, master) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task Executer(string chaine, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<T> Valeur<T>(string chaine, string sql, params (string Nom, object Valeur)[] p)
        => (T)(await LignesBrutes(chaine, sql, p))[0][0]!;

    private static async Task<List<string>> Lignes(string chaine, string sql, params (string Nom, object Valeur)[] p)
        => [.. (await LignesBrutes(chaine, sql, p)).Select(l => Convert.ToString(l[0], System.Globalization.CultureInfo.InvariantCulture) ?? "")];

    private static async Task<List<object?[]>> LignesBrutes(string chaine, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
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

/// <summary>La copie de dev du poste (%LOCALAPPDATA%\RigV3\donnees-dev.json, ecrit par donnees-dev.ps1) et le compte sa du SQL Server Docker
/// (comme tests/AnalyseDcaStockageCheck).</summary>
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
        var mdp = Environment.GetEnvironmentVariable("RIGV3_SQL_MDP") is { Length: > 0 } m ? m : "RigV3_dev_2026!";
        return new DonneesDev(T("serveur"), T("baseV3"), T("commune"), T("greffe"), T("compte"), mdp);
    }
}
