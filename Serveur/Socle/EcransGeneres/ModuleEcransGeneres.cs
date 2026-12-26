using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les routes des ecrans generes : les LIGNES (cherchees ou non), UNE FICHE, et les GESTES (modes d'emploi :
/// LecteurEcran.cs, EcrivainEcran.cs). La base est la base V3 du greffe de l'adresse, ouverte par le catalogue commun
/// (aucune chaine ici, aucun repli sur une autre base) ; l'agent y est admis (PolitiquesSocle.AgentAdmis), et un geste ou un lot exige en
/// plus la fonction RIG v2 de l'ecran (DroitsDesGestes.cs : 403 avec le motif de la V2, rien d'ecrit). Une procedure
/// sans lecteur rend Branchee = faux (l'ecran garde ses exemples) ; sans ecrivain, un geste rend SansEcrivain (rien
/// d'ecrit, l'ecran dit « Demonstration »).
/// </summary>
internal sealed class ModuleEcransGeneres : IModuleServeur
{
    /// <summary>Le nombre maximal de lignes rendues : une liste de travail, pas une extraction.</summary>
    public const int Plafond = 200;

    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(LecteursEcrans.Decouvrir(typeof(ModuleEcransGeneres).Assembly));
        var ecrivains = EcrivainsEcrans.Decouvrir(typeof(ModuleEcransGeneres).Assembly);
        foreach (var regle in ecrivains.ParProcedure.Values.OfType<IEcrivainRegle>()) regle.Regler(configuration);
        services.AddSingleton(ecrivains);
        // L'acheminement de la file des messages batch vers COMMUN_RIG (lot 18 du plan-0b5d53ce) : seulement si son reglage l'active.
        if (configuration.GetValue(MessagesBatchV2.Reglage, false)) services.AddHostedService<MessagesBatchContinu>();
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        // Ce qu'un geste deja valide ne peut plus faire echouer va au journal technique (EcrivainsEcrans.VisualisablesApresValidationAsync).
        EcrivainsEcrans.Journal = routes.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(EcrivainsEcrans).FullName!);
        routes.MapGet(RoutesEcransGeneres.Lignes, async (string greffe, string procedure, string? texte, string[]? critere, HttpContext http,
                                                         CatalogueGreffes c, LecteursEcrans lecteurs, ServiceDroits droits, BaseRig commune,
                                                         CancellationToken ct) =>
        {
            if (!lecteurs.ParProcedure.TryGetValue(procedure, out var lecteur))
                return Results.Ok(new LignesEcran(procedure, false, [], 0, Plafond));
            var recherche = RechercheEcran.Lire(texte, critere);
            return await SurLaBase(c, greffe, ct, async cn =>
            {
                // Une recherche ne va dans la base que si le lecteur sait chercher ; sinon la liste de travail, et l'ecran
                // filtre ce qu'il a (Cherchee = faux). Une liste qui depend de l'agent (ILectureDeLAgent) le recoit, comme un geste.
                // fix-ok: ajout du socle (lot 16 du plan-0b5d53ce), pas un correctif -- cause mesuree : cette route n'avait ni HttpContext ni
                // ServiceDroits, aucun lecteur ne pouvait savoir quel agent lit (les favoris des requetes, OPE_REQUETE.cs:115-158). Le
                // courriel a la hotline, ajoute puis retire le meme jour (decision du chef, msg-3ce26169), ne touche plus la route des gestes.
                var cherche = !recherche.Vide && lecteur is IRechercheEcran;
                var agent = lecteur is ILectureDeLAgent ? await droits.AppelantAsync(http, commune, cn, ct) : null;
                var lues = agent is not null
                    ? await ((ILectureDeLAgent)lecteur).LireAsync(cn, agent, recherche, DateTime.Now, Plafond, ct)
                    : cherche
                    ? await ((IRechercheEcran)lecteur).ChercherAsync(cn, recherche, DateTime.Now, Plafond, ct)
                    : await lecteur.LireAsync(cn, DateTime.Now, Plafond, ct);
                return Results.Ok(new LignesEcran(procedure, true, [.. lues.Lignes], lues.Total, Plafond)
                                  {
                                      Cherchee = cherche, Chercheur = lecteur is IRechercheEcran,
                                      CriteresCherches = lecteur is IRechercheEcran chercheur ? [.. chercheur.Criteres] : [],
                                      TotalParGroupe = lues.TotalParGroupe?.ToDictionary(StringComparer.Ordinal),
                                  });
            });
        }).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapGet(RoutesEcransGeneres.Fiche, async (string greffe, string procedure, string id, CatalogueGreffes c, LecteursEcrans lecteurs,
                                                        CancellationToken ct) =>
        {
            if (!lecteurs.ParProcedure.TryGetValue(procedure, out var lecteur) || lecteur is not IFicheEcran fiches)
                return Results.NotFound(new { motif = $"La procédure {procedure} ne lit pas encore de fiche dans la base du greffe." });
            return await SurLaBase(c, greffe, ct, async cn => await fiches.LireFicheAsync(cn, id, DateTime.Now, ct) is { } fiche
                ? Results.Ok(fiche)
                : Results.NotFound(new { motif = $"Rien ne porte l'identifiant {id} dans la base du greffe {greffe}." }));
        }).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // Ce qui est inscrit au dossier d'une saisie, a choisir au lieu de le retaper (InscritsDuDossier.cs) : lecture seule.
        routes.MapGet(RoutesEcransGeneres.Choix, async (string greffe, string procedure, string? demande, string? dossier, CatalogueGreffes c, LecteursEcrans lecteurs, CancellationToken ct) =>
            lecteurs.ParProcedure.GetValueOrDefault(procedure) is IChoixEcran choix
                ? await SurLaBase(c, greffe, ct, async cn => Results.Ok(await choix.LireChoixAsync(cn, demande?.Trim() ?? "", dossier?.Trim() ?? "", ct)))
                : Results.NotFound(new { motif = $"La procédure {procedure} n'a pas de liste à choisir au dossier." })).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // Les editions d'une demande et le document produit d'une edition (lot 5 du plan-0b5d53ce, decision du chef : le tableau des editions
        // de RIG v2 et son document, ouvert comme Document.AffichageByIdDemandeEdition) : lecture seule.
        routes.MapGet(RoutesEcransGeneres.EditionsDemande, async (string greffe, int id, CatalogueGreffes c, CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn => Results.Ok(await EditionsV2.DeLaDemandeAsync(cn, id, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        // Un document que la V3 fabrique a ce « Visualiser » est date et range a l'heure du greffe (SED-015 CA05), pas a celle du serveur.
        routes.MapGet(RoutesEcransGeneres.DocumentEdition, async (string greffe, int id, CatalogueGreffes c, TimeProvider horloge, CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn =>
            {
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                return await EditionsV2.DocumentAsync(cn, id, maintenant, ct) is { } document
                    ? Results.Ok(document)
                    : Results.NotFound(new { motif = $"Aucune édition ne porte l'identifiant {id} dans la base du greffe {greffe}." });
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // La minute REDA que le Word du poste vient d'assembler, rangee dans la GED et liee a son edition (lot 5 du plan-e7d4ca9f, ProductionV3) :
        // le prochain « Visualiser » la relit sans la refaire. Rend le document range.
        routes.MapPost(RoutesEcransGeneres.DocumentEdition, async (string greffe, int id, DocumentEdition minute, CatalogueGreffes c, TimeProvider horloge,
                                                                  CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn =>
            {
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                return await Editions.ProductionV3.RangerMinuteAsync(cn, id, minute, maintenant, ct) is { } refus
                    ? Results.BadRequest(new { motif = refus })
                    : Results.Ok(await EditionsV2.DocumentAsync(cn, id, maintenant, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // Le fichier d'une piece numerisee de RIG v2, lu dans la GED de la base V3 (lot 1 du plan-e7d4ca9f, PiecesNumerisees) : lecture seule.
        routes.MapGet(RoutesEcransGeneres.DocumentNumerisee, async (string greffe, Guid guid, CatalogueGreffes c, CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn => await PiecesNumerisees.DocumentAsync(cn, guid, ct) is { } document
                ? Results.Ok(document)
                : Results.NotFound(new { motif = $"La pièce numérisée {guid:D} n'est pas dans la GED de RIG V3 du greffe {greffe} : elle n'a pas été reprise." })))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // Le document recu au coffre-fort (PROC_DCOFFRE), pour l'agent qui a l'ecran : il le lit avant de l'accepter ou de le refuser.
        routes.MapGet(RoutesEcransGeneres.DocumentCoffre, async (string greffe, string demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn =>
            {
                var moi = await droits.AppelantAsync(http, commune, cn, ct);
                if (moi is null) return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                if (await NonAutoriseAsync("PROC_DCOFFRE", http, droits, commune, moi, ct) is { } refus) return refus;
                return await LecteurDepotsCoffre.DocumentAsync(cn, demande, ct) is { } document
                    ? Results.Ok(document)
                    : Results.NotFound(new { motif = $"Le document de la demande {demande} n'est pas dans la GED de RIG V3." });
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapGet(RoutesEcransGeneres.PieceLrar, async (string greffe, string id, string nature, CatalogueGreffes c, CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn => await LecteurRetourNotificationDemat.PieceAsync(cn, id, nature, ct) is { } piece
                ? Results.Ok(piece)
                : Results.NotFound(new { motif = "Pièce indisponible pour ce retour dématérialisé." })))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesEcransGeneres.Gestes, async (string greffe, string procedure, GesteEcran geste, HttpContext http, CatalogueGreffes c,
                                                          EcrivainsEcrans ecrivains, ServiceDroits droits, BaseRig commune,
                                                          DistributeurNumeros numeros, CancellationToken ct) =>
        {
            if (!ecrivains.ParProcedure.TryGetValue(procedure, out var ecrivain) || !ecrivain.Gestes.Contains(geste.Type))
                return Results.Ok(new ResultatGeste(false, ecrivain is null
                    ? $"Aucun écrivain pour {procedure} : rien n'est enregistré."
                    : $"{ecrivain.Ecran} n'écrit pas encore le geste {geste.Type} : rien n'est enregistré.") { SansEcrivain = true });
            return await SurLaBase(c, greffe, ct, async cn =>
            {
                var moi = await droits.AppelantAsync(http, commune, cn, ct);
                if (moi is null) return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                if (await NonAutoriseAsync(procedure, http, droits, commune, moi, ct) is { } refus) return refus;
                var resultat = await EcrivainsEcrans.JouerAsync(ecrivain, cn, geste, moi, DateTime.Now, numeros, ct, Courriels(http, greffe));
                // « Vérifier » dont les controles passent : rien d'ecrit, mais rien de refuse (200, ControlesPasses).
                return resultat.Fait || resultat.ControlesPasses ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
            });
        }).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // PAR LOT (lot 2 du plan-0b5d53ce) : le meme ecrivain, ligne par ligne, chacune dans sa transaction (EcrivainsEcrans.JouerLotAsync).
        // 200 meme avec des lignes refusees : chaque ligne porte le sien. Un lot illisible (vide, trop long, deux reperes egaux) : 400, rien joue.
        routes.MapPost(RoutesEcransGeneres.Lots, async (string greffe, string procedure, LotGestes lot, HttpContext http, CatalogueGreffes c,
                                                        EcrivainsEcrans ecrivains, ServiceDroits droits, BaseRig commune,
                                                        DistributeurNumeros numeros, ILogger<ModuleEcransGeneres> journal, CancellationToken ct) =>
        {
            if (lot.Lignes.Length == 0 || lot.Lignes.Length > LotGestes.Plafond)
                return Results.BadRequest(new { motif = $"Un envoi porte de 1 à {LotGestes.Plafond} lignes ({lot.Lignes.Length} reçues)." });
            if (lot.Lignes.Select(l => l.Cle).Distinct(StringComparer.Ordinal).Count() != lot.Lignes.Length)
                return Results.BadRequest(new { motif = "Deux lignes du lot portent le même repère : leurs résultats se confondraient." });
            if (!ecrivains.ParProcedure.TryGetValue(procedure, out var ecrivain) || !ecrivain.Gestes.Contains(lot.Type))
            {
                var motif = ecrivain is null
                    ? $"Aucun écrivain pour {procedure} : rien n'est enregistré."
                    : $"{ecrivain.Ecran} n'écrit pas encore le geste {lot.Type} : rien n'est enregistré.";
                return Results.Ok(new ResultatLot([.. lot.Lignes.Select(l => new ResultatLigneLot(l.Cle, new ResultatGeste(false, motif) { SansEcrivain = true }))]));
            }
            return await SurLaBase(c, greffe, ct, async cn =>
            {
                var moi = await droits.AppelantAsync(http, commune, cn, ct);
                if (moi is null) return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                // Le droit de l'ecran, une fois pour tout le lot : refuse, aucune ligne n'est jouee.
                if (await NonAutoriseAsync(procedure, http, droits, commune, moi, ct) is { } refus) return refus;
                return Results.Ok(await EcrivainsEcrans.JouerLotAsync(ecrivain, cn, lot, moi, () => DateTime.Now, numeros,
                    (ligne, e) => journal.LogError(e, "Lot {Procedure} du greffe {Greffe}, ligne {Cle} : erreur, ligne annulee.", procedure, greffe, ligne.Cle),
                    ct, Courriels(http, greffe)));
            });
        }).RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    /// <summary>
    /// 403 avec le motif de RIG v2 si l'agent n'a aucune fonction de l'ecran <paramref name="procedure"/> (DroitsDesGestes.cs : la regle,
    /// la fonction de chaque ecran et sa source V2) ; null s'il peut jouer ses gestes. Lot 20 du plan-78e3a1ea.
    /// </summary>
    private static async Task<IResult?> NonAutoriseAsync(string procedure, HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi,
                                                         CancellationToken ct)
        => await DroitsDesGestes.RefusAsync(procedure, async (fonction, c) => (await droits.VerifierAsync(http, commune, moi, fonction, c)).Autorise, ct)
               is { } motif
            ? Results.Json(new { motif }, statusCode: StatusCodes.Status403Forbidden)
            : null;

    /// <summary>
    /// L'envoi des courriels d'un geste ecrit (GesteEnCours.EnvoyerApres), apres sa validation, par le socle des courriels du greffe
    /// (ServiceCourriels.EnvoyerComposeAsync : hors production, un .eml dans la boite de depot) ; rend la phrase du message du geste. Le geste
    /// est deja enregistre : une panne de l'envoi est dite, jamais levee (comme RejetCommandesWeb.NotifierAsync). Lot 55 du plan-0b5d53ce.
    /// </summary>
    internal static Func<RigV3.Serveur.Socle.Courriels.CourrielCompose, CancellationToken, Task<string>> Courriels(HttpContext http, string greffe)
        => async (courriel, ct) =>
        {
            try
            {
                var envoi = await http.RequestServices.GetRequiredService<RigV3.Serveur.Socle.Courriels.ServiceCourriels>().EnvoyerComposeAsync(greffe, courriel, ct);
                return envoi.Etat switch
                {
                    RigV3.Contrats.Socle.EtatsCourriel.Envoye => $"Courriel « {courriel.Sujet} » envoyé à {courriel.Destinataires}.",
                    RigV3.Contrats.Socle.EtatsCourriel.Ignore => $"Courriel « {courriel.Sujet} » à {courriel.Destinataires} : hors production, déposé dans la boîte de dépôt ({envoi.FichierDepot}).",
                    _ => $"Courriel « {courriel.Sujet} » NON envoyé : {envoi.Erreur ?? "le courriel n'a pas pu partir"}.",
                };
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                http.RequestServices.GetRequiredService<ILogger<ModuleEcransGeneres>>().LogError(e, "Courriel NON envoye apres un geste du greffe {Greffe}.", greffe);   // sans l'objet : il nomme une partie
                return $"Courriel « {courriel.Sujet} » NON envoyé : {e.Message}";
            }
        };

    /// <summary>
    /// <paramref name="faire"/> sur la base V3 du greffe <paramref name="greffe"/>. La politique AgentAdmis vient d'ouvrir la
    /// meme base pour juger l'agent ; si elle ne s'ouvre plus entre-temps, la reponse est celle de la politique (404 / 503),
    /// jamais une autre base.
    /// </summary>
    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> faire)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await faire(cn);
    }
}

/// <summary>
/// Un ecrivain qui lit, HORS de la base du greffe, une base que le serveur regle (la base des echanges de RIG v2,
/// Recopie:BaseEchanges : le XML d'une commande web) : le module lui donne la configuration du serveur au demarrage, apres
/// l'avoir trouve (EcrivainsEcrans.Decouvrir le cree sans argument). Un ecrivain non regle (un banc qui le cree lui-meme) dit que
/// le reglage manque. Lot 6 du plan-0b5d53ce (03/12/2026).
/// </summary>
internal interface IEcrivainRegle
{
    void Regler(IConfiguration configuration);
}
