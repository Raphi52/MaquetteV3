using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// L'analyse du flux <c>idFlux</c> dans la base V3 du greffe <c>codeGreffe</c>. Celle du serveur est <see cref="ModuleAnalyseDepots.Composer"/> ;
/// un banc en inscrit une autre AVANT les modules (ServeurRig.Construire, « avant ») : l'inscription du module ne la remplace pas.
/// </summary>
public delegate Task<Analyse> AnalyseDuGreffe(SqlConnection baseGreffe, string codeGreffe, int idFlux, CancellationToken ct);

/// <summary>
/// L'ANALYSE DES DEPOTS DE COMPTES ANNUELS DEMATERIALISES, publiee (lot 4 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md). Quatre
/// routes, toutes sur la base V3 du greffe de l'adresse et pour un agent admis (<see cref="PolitiquesSocle.AgentAdmis"/>) -- adresses et
/// formes : Contrats/Socle/AnalyseDepots.cs.
///
///  - POST <see cref="RoutesAnalyseDepots.Flux"/> : lance l'analyse du flux. Identifiant absent, non numerique, negatif ou nul : 400, rien
///    d'ecrit. Flux inconnu (aucune ligne edi.ComptesRecus) : 404, rien d'ecrit. Sinon une ligne « EnCours » (une seule par flux, la seconde
///    demande rend celle-ci : StockageAnalyses.OuvrirAsync) et le moteur tourne EN ARRIERE-PLAN (<see cref="ExecutionAnalyses"/>) : lire les
///    pieces d'un flux prend de quelques secondes a plusieurs minutes, la lecture IA jusqu'a son delai par dossier. L'ecran relit par GET.
///  - GET <see cref="RoutesAnalyseDepots.Flux"/> : la derniere analyse du flux, perimee ou non (StockageAnalyses.Peremption).
///  - POST <see cref="RoutesAnalyseDepots.Avis"/> : l'avis de l'agent sur un controle ; 400 pour un controle inconnu de l'analyse ou une
///    analyse perimee, 404 pour une analyse inconnue.
///  - GET <see cref="RoutesAnalyseDepots.Dossier"/> (lot 5, l'ecran) : les flux DCADEMAT d'un dossier, par son numero de gestion ou son SIREN
///    (FluxDesDossiers.cs) ; 400 dossier vide ou trop long, 404 dossier introuvable.
///
/// LE MOTEUR, compose par les reglages du serveur (<see cref="Composer"/>) : les pieces par LecturePdf (lot 2, section AnalyseDepots:Pieces),
/// la lecture IA par LecteurIa (lot 3, section AnalyseDepots:LectureIa ; absente = porte fermee, aucun envoi), le catalogue des questions
/// QuestionsDca.Controles. Un lecteur par analyse (les limites de la lecture IA sont celles d'un dossier). Publique pour <see cref="Composer"/> :
/// le banc tests/AnalyseDcaStockageCheck enveloppe le moteur du serveur (panne, analyse retenue) sans le recomposer.
/// </summary>
public sealed class ModuleAnalyseDepots : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        // Lus une fois. OptionsPieces leve sur une limite qui ne lirait rien : le serveur ne demarre pas ainsi (LecturePdf.cs).
        services.AddSingleton(OptionsPieces.Lire(configuration));
        services.AddSingleton(OptionsLecteurIa.Lire(configuration));
        // La detection locale des signatures (lot 15) : section AnalyseDepots:Signature absente = eteinte. Un detecteur pour le serveur : son
        // modele est ouvert une fois, au premier controle de signature.
        var signature = OptionsSignature.Lire(configuration) is { } s ? new DetecteurSignature(s) : null;
        services.TryAddSingleton<AnalyseDuGreffe>(sp => Composer(sp.GetRequiredService<OptionsPieces>(), sp.GetRequiredService<OptionsLecteurIa>(),
            sp.GetRequiredService<CatalogueGreffes>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LecteurIa).FullName!), signature));
        services.AddSingleton<ExecutionAnalyses>();
        services.AddHostedService(sp => sp.GetRequiredService<ExecutionAnalyses>());
    }

    /// <summary>Le moteur du serveur : LecturePdf du greffe (et les noms de fichiers declares, lus dans sa base), un LecteurIa par analyse,
    /// les controles de QuestionsDca (decisions des lots 2 et 3), et le detecteur de signatures s'il est regle (lot 15).</summary>
    public static AnalyseDuGreffe Composer(OptionsPieces pieces, OptionsLecteurIa ia, CatalogueGreffes catalogue, ILogger journal,
                                           DetecteurSignature? signature = null)
        => PoserJournal(journal, (baseGreffe, codeGreffe, idFlux, ct) =>
            new MoteurAnalyse(LecturePdf.PourGreffe(pieces, codeGreffe, c => catalogue.OuvrirBaseV3Async(codeGreffe, c)),
                              new LecteurIa(ia, journal), QuestionsDca.Controles, signature: signature)
                .AnalyserAsync(baseGreffe, idFlux, ct));

    /// <summary>Le journal technique du moteur (JournalAnalyse.cs) : celui du serveur, fixe a la composition.</summary>
    private static AnalyseDuGreffe PoserJournal(ILogger journal, AnalyseDuGreffe analyser) { JournalAnalyse.Journal = journal; return analyser; }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesAnalyseDepots.Flux, (string greffe, string? flux, bool? forcer, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, OptionsPieces pieces, ExecutionAnalyses execution, CancellationToken ct) =>
        {
            if (Identifiant(flux) is (_, { } refus)) return Task.FromResult(Refus(refus));
            var id = Identifiant(flux).Id;
            return PourLAgent(http, c, droits, commune, greffe, ct, async (cn, moi) =>
            {
                if (await StockageAnalyses.EtatDuFluxAsync(cn, pieces, greffe, id, ct) is not { } etat) return FluxIntrouvable(id);
                var (analyse, nouvelle) = await StockageAnalyses.OuvrirAsync(cn, id, etat, moi.CompteWindows, forcer ?? false, execution.Abandon, ct);
                if (nouvelle) execution.Demarrer(greffe, analyse.Id, id);
                var reponse = new AnalyseDuFlux(id, await StockageAnalyses.EnregistreeAsync(cn, analyse, etat, ct));
                return nouvelle ? Results.Accepted(RoutesAnalyseDepots.PourFlux(greffe, id), reponse) : Results.Ok(reponse);
            });
        });

        groupe.MapGet(RoutesAnalyseDepots.Flux, (string greffe, string? flux, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                 BaseRig commune, OptionsPieces pieces, CancellationToken ct) =>
        {
            if (Identifiant(flux) is (_, { } refus)) return Task.FromResult(Refus(refus));
            var id = Identifiant(flux).Id;
            return PourLAgent(http, c, droits, commune, greffe, ct, async (cn, _) =>
            {
                if (await StockageAnalyses.EtatDuFluxAsync(cn, pieces, greffe, id, ct) is not { } etat) return FluxIntrouvable(id);
                var derniere = await StockageAnalyses.DerniereAsync(cn, id, ct);
                return Results.Ok(new AnalyseDuFlux(id, derniere is null ? null : await StockageAnalyses.EnregistreeAsync(cn, derniere, etat, ct)));
            });
        });

        // Les flux d'un dossier, pour que l'ecran DCA trouve le flux a analyser (lot 5 : FluxDesDossiers.cs). Lecture seule.
        groupe.MapGet(RoutesAnalyseDepots.Dossier, (string greffe, string? dossier, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                    BaseRig commune, CancellationToken ct) =>
        {
            if (FluxDesDossiers.Refus(dossier) is { } refus) return Task.FromResult(Refus(refus));
            return PourLAgent(http, c, droits, commune, greffe, ct, async (cn, _) =>
                await FluxDesDossiers.LireAsync(cn, dossier!.Trim(), ct) is { } lu
                    ? Results.Ok(lu)
                    : Results.NotFound(new RefusGreffe($"dossier introuvable : aucun dossier RCS ne porte le numéro de gestion ou le SIREN « {Court(dossier!.Trim())} »")));
        });

        groupe.MapPost(RoutesAnalyseDepots.Avis, (string greffe, AvisEnvoye? avis, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, OptionsPieces pieces, CancellationToken ct) =>
        {
            if (RefusAvis(avis) is { } refus) return Task.FromResult(Refus(refus));
            var controle = avis!.Controle!.Trim();
            return PourLAgent(http, c, droits, commune, greffe, ct, async (cn, moi) =>
            {
                if (await StockageAnalyses.ParIdAsync(cn, avis.IdAnalyse, ct) is not { } analyse)
                    return Results.NotFound(new RefusGreffe($"analyse introuvable : aucune analyse n° {avis.IdAnalyse} dans ce greffe"));
                if (await StockageAnalyses.EtatDuFluxAsync(cn, pieces, greffe, analyse.IdFlux, ct) is not { } etat)
                    return Refus($"analyse périmée : le flux {analyse.IdFlux} n'existe plus dans edi.ComptesRecus");
                var lue = await StockageAnalyses.EnregistreeAsync(cn, analyse, etat, ct);
                if (lue.Perimee == true) return Refus($"analyse périmée : {lue.RaisonPerimee}. Relancez l'analyse avant de donner votre avis.");
                if (!StockageAnalyses.Controles(analyse).Contains(controle))
                    return Refus($"contrôle « {Court(controle)} » inconnu de l'analyse n° {analyse.Id} (état {analyse.Etat})");
                await StockageAnalyses.DonnerAvisAsync(cn, analyse.Id, controle, avis.DAccord!.Value, avis.Commentaire, moi, ct);
                return Results.Ok(new AnalyseDuFlux(analyse.IdFlux, await StockageAnalyses.EnregistreeAsync(cn, analyse, etat, ct)));
            });
        });
    }

    /// <summary>L'identifiant du flux de l'adresse ; le refus s'il est absent, non numerique, negatif ou nul (cadrage, « Cas limites d'entree »).</summary>
    internal static (int Id, string? Refus) Identifiant(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
            return (0, "identifiant du flux absent : l'adresse se termine par le numéro du flux edi.ComptesRecus (Id)");
        if (!int.TryParse(texte.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id))
            return (0, $"identifiant du flux « {Court(texte)} » non numérique : un nombre entier est attendu");
        return id <= 0 ? (0, $"identifiant du flux {id} négatif ou nul : un nombre entier positif est attendu") : (id, null);
    }

    private static string? RefusAvis(AvisEnvoye? avis)
        => avis is null ? "avis absent : l'analyse, le contrôle et d'accord / pas d'accord sont attendus"
         : avis.IdAnalyse <= 0 ? $"identifiant de l'analyse absent, négatif ou nul ({avis.IdAnalyse})"
         : string.IsNullOrWhiteSpace(avis.Controle) ? "contrôle absent : l'identifiant du contrôle de l'analyse est attendu"
         : avis.DAccord is null ? "avis absent : d'accord ou pas d'accord (dAccord) est attendu"
         : avis.Commentaire is { Length: > StockageAnalyses.LongueurCommentaire }
             ? $"commentaire trop long : {avis.Commentaire.Length} caractères, {StockageAnalyses.LongueurCommentaire} au plus"
         : null;

    private static string Court(string s) => s.Length <= 60 ? s : s[..60] + "…";

    private static IResult Refus(string motif) => Results.BadRequest(new RefusGreffe(motif));

    private static IResult FluxIntrouvable(int id)
        => Results.NotFound(new RefusGreffe($"flux introuvable : aucune ligne edi.ComptesRecus ne porte l'identifiant {id}"));

    /// <summary>Le travail d'une route sur la base V3 du greffe, pour l'agent de la session dans CETTE base (comme ModulePreferences).</summary>
    private static async Task<IResult> PourLAgent(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, string greffe,
                                                  CancellationToken ct, Func<SqlConnection, Appelant, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn)
        {
            // La politique AgentAdmis vient de l'admettre dans cette base : absent ici, le compte a ete supprime entre-temps.
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Results.Forbid();
            return await travail(cn, moi);
        }
    }
}

/// <summary>
/// LE MOTEUR EN ARRIERE-PLAN : une tache par analyse lancee, hors de la requete qui l'a demandee. Ce que le moteur rend est ecrit sur la
/// ligne « EnCours » (StockageAnalyses.TerminerAsync). Une EXCEPTION qui sort du moteur n'est jamais avalee : l'analyse est enregistree
/// « Impossible » avec « erreur du moteur : type : message », et l'erreur va au journal du serveur. A l'arret du serveur, les analyses en
/// cours sont annulees et enregistrees « analyse interrompue » ; si meme cette ecriture echoue (base muette), la ligne reste « EnCours » et la
/// demande suivante la ferme passe le delai d'abandon (<see cref="Abandon"/>).
/// </summary>
internal sealed class ExecutionAnalyses(CatalogueGreffes catalogue, AnalyseDuGreffe analyser, OptionsLecteurIa ia, ILogger<ExecutionAnalyses> journal)
    : IHostedService
{
    private readonly CancellationTokenSource _arret = new();
    private readonly ConcurrentDictionary<int, Task> _enCours = new();

    /// <summary>Au-dela, une analyse « EnCours » est tenue pour abandonnee : 30 minutes, ou le delai par dossier de la lecture IA + 20 minutes.</summary>
    public TimeSpan Abandon { get; } = TimeSpan.FromMinutes(Math.Max(30, ia.DelaiDossier.TotalMinutes + 20));

    /// <summary>Lance le moteur sur l'analyse <paramref name="idAnalyse"/>, ecrite « EnCours » par l'appelant.</summary>
    public void Demarrer(string codeGreffe, int idAnalyse, int idFlux)
    {
        // fix-ok: SANS le contexte de la requete qui la lance. Herite, il portait le parcours de la requete (Parcours.Courant, variable de
        // contexte qui garde son HttpContext) : la requete finie, le journal technique (Supervision/JournalErreurs.cs:307 et :178,
        // ParcoursCourant.Greffe) levait ObjectDisposedException, et une erreur du moteur laissait l'analyse « EnCours » sans trace au journal
        // (mesure : banc AnalyseDcaStockageCheck, flux 89213 ; defaut remis, le banc rougit).
        // Inscrite AVANT de partir : la tache se retire elle-meme en finissant, jamais avant d'etre inscrite.
        using (ExecutionContext.SuppressFlow())
        {
            var tache = new Task<Task>(() => ExecuterAsync(codeGreffe, idAnalyse, idFlux));
            _enCours[idAnalyse] = tache.Unwrap();
            tache.Start(TaskScheduler.Default);
        }
    }

    private async Task ExecuterAsync(string codeGreffe, int idAnalyse, int idFlux)
    {
        var ct = _arret.Token;
        try
        {
            Analyse? analyse = null;
            string? raison = null;
            try
            {
                await using var cn = await catalogue.OuvrirBaseV3Async(codeGreffe, ct);
                analyse = await analyser(cn, codeGreffe, idFlux, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                raison = "analyse interrompue : le serveur s'est arrêté pendant l'analyse";
            }
            catch (Exception ex)
            {
                raison = $"erreur du moteur : {ex.GetType().Name} : {ex.Message}";
                journal.LogError(ex, "Analyse DCA n° {Analyse} (flux {Flux}, greffe {Greffe}) : erreur du moteur, l'analyse est enregistrée « Impossible »",
                                 idAnalyse, idFlux, codeGreffe);
            }
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await using var cn = await catalogue.OuvrirBaseV3Async(codeGreffe, limite.Token);
                var ecrite = analyse is not null ? await StockageAnalyses.TerminerAsync(cn, idAnalyse, analyse, limite.Token)
                                                 : await StockageAnalyses.ImpossibleAsync(cn, idAnalyse, raison!, limite.Token);
                if (!ecrite)
                    journal.LogWarning("Analyse DCA n° {Analyse} (flux {Flux}) : elle n'était plus en cours (fermée comme abandonnée), son résultat n'est pas écrit", idAnalyse, idFlux);
            }
            catch (Exception ex)
            {
                journal.LogError(ex, "Analyse DCA n° {Analyse} (flux {Flux}, greffe {Greffe}) : résultat NON enregistré ; elle reste « en cours » et sera fermée « Impossible » après {Minutes} minutes",
                                 idAnalyse, idFlux, codeGreffe, (int)Abandon.TotalMinutes);
            }
        }
        finally { _enCours.TryRemove(idAnalyse, out _); }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>A l'arret : les analyses en cours sont annulees, puis attendues le temps d'enregistrer leur interruption.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _arret.CancelAsync();
        try { await Task.WhenAll(_enCours.Values).WaitAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            journal.LogWarning("Arrêt du serveur : {Nombre} analyse(s) DCA encore en cours n'ont pas fini d'enregistrer leur interruption", _enCours.Count);
        }
    }
}
