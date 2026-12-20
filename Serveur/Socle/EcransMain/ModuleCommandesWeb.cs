using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB) : les routes des gestes « Mettre en attente » et « Valider » (EcritureCommandesWeb.cs),
/// « Rejeter » (RejetCommandesWeb.cs) et « Créer le non-inscrit » (CreationNonInscritCommandesWeb.cs). L'écran lit RoutesCommandesWeb.Tableau (ici, lot 4 du plan « Commandes web : automate de
/// traitement ») ; la liste brute RoutesCommandesWeb.Commandes reste dans ModuleEcransMain, la recherche du débiteur
/// RoutesRequisitions.Entreprises. Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026.
/// </summary>
internal sealed class ModuleCommandesWeb : IModuleServeur
{
    /// <summary>L'automate des commandes web (AutomateCommandesWeb.cs) : sa passe périodique, et le service de « Lancer l'automate ».</summary>
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<AutomateCommandesWeb>();
        services.AddHttpClient<ConsultationCommandesWeb>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddHostedService(sp => sp.GetRequiredService<AutomateCommandesWeb>());
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var commun = routes.ServiceProvider.GetRequiredService<IConfiguration>()[Recopie.SourcesCommunes.ReglageCommun];
        void Lecture<T>(string route, Func<SqlConnection, Appelant, string, T, CancellationToken, Task<IResult>> lire)
            => routes.MapPost(route, (string greffe, [Microsoft.AspNetCore.Mvc.FromBody] T demande, HttpContext http,
                CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
                => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
                {
                    if (await droits.AppelantAsync(http, commune, cn, ct) is not { } agent)
                        return Results.Json(new { motif = AdressesCommandesWeb.AccesRefuse }, statusCode: StatusCodes.Status403Forbidden);
                    return await lire(cn, agent, greffe, demande, ct);
                })).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        static IResult Consulter(object? valeur) => valeur is null
            ? Results.Json(new { motif = AdressesCommandesWeb.AccesRefuse }, statusCode: StatusCodes.Status403Forbidden)
            : Results.Ok(valeur);
        Lecture<DemandeApercuCommande>(RoutesEnvoisCommandesWeb.Apercu, async (cn,a,g,demande,ct) =>
            Consulter(await EcritureCommandesWeb.ApercuAsync(cn,a,g,demande,ct,commun)));
        Lecture<int>(RoutesCommandesWeb.Adresse, async (cn,a,g,id,ct) => Consulter(await AdressesCommandesWeb.LireAsync(cn,a,g,id,ct)));
        Lecture<int>(RoutesCommandesWeb.Enveloppe, async (cn,a,g,id,ct) => Consulter(await EcritureCommandesWeb.LireEnveloppeAsync(cn,a,g,id,ct)));
        Lecture<RechercheLocalitesCommande>(RoutesCommandesWeb.Localites, async (cn,a,g,r,ct) => Consulter(await AdressesCommandesWeb.LocalitesAsync(cn,a,g,r,ct)));
        Lecture<RechercheVoiesCommande>(RoutesCommandesWeb.Voies, async (cn,a,g,r,ct) => Consulter(await AdressesCommandesWeb.VoiesAsync(cn,a,g,r,ct)));

        GesteFaitMain.PublierPourGreffe(routes, RoutesCommandesWeb.Correction, EcritureCommandesWeb.Ecran, nameof(AdressesCommandesWeb),
            EcritureCommandesWeb.Gestes, async (g, greffe, ct) =>
            {
                if (g.Demande.Valeurs.GetValueOrDefault(nameof(CorrectionCommande)) is not { } json)
                    return IssueGeste.Refuser("Correction absente.");
                CorrectionCommande? correction;
                try { correction = JsonSerializer.Deserialize<CorrectionCommande>(json); }
                catch (JsonException) { return IssueGeste.Refuser("Correction illisible."); }
                return correction is null ? IssueGeste.Refuser("Correction absente.")
                    : await AdressesCommandesWeb.CorrigerAsync(g, greffe, correction, ct);
            });
        GesteFaitMain.PublierPourGreffe(routes, RoutesCommandesWeb.Envoyer, EcritureCommandesWeb.Ecran, nameof(EcritureCommandesWeb),
            EcritureCommandesWeb.Gestes, async (g, greffe, ct) =>
                g.Demande.Valeurs.Count == 0 && g.Demande.Ids is [var cle] && int.TryParse(cle, out var id)
                    ? await EcritureCommandesWeb.EnvoyerEnveloppeAsync(g, greffe, new(id), ct)
                    : IssueGeste.Refuser("Sélectionnez une seule commande de l'enveloppe."));
        routes.MapPost(LectureDecisionCommandeWeb.Route, (string greffe, LectureDecisionCommandeWeb demande, HttpContext http,
            CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } agent)
                    return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                return Results.Ok(await DecisionsCommandesWeb.LireAsync(cn, agent, greffe, demande.Commande, demande.Valeurs, DateTime.Now, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapPost(ConsultationCommandeWeb.Route, (string greffe, ConsultationCommandeWeb demande, HttpContext http,
            CatalogueGreffes c, ServiceDroits droits, BaseRig commune, ConsultationCommandesWeb consultation, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } agent)
                    return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                return await consultation.LireAsync(cn, greffe, demande,
                    () => AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct), ct);
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        // Ce que l'écran montre (lot 4 du plan « Commandes web : automate de traitement ») : les comptes de toute la base et les lignes du
        // tableau de sa tuile (LectureCommandesWeb.LireTableauAsync) ; un tableau inconnu est refusé (400).
        routes.MapPost(RoutesCommandesWeb.Tableau, (string greffe, RechercheCommandesWeb recherche, CatalogueGreffes c,
            HttpContext http, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => LectureCommandesWeb.TableauConnu(recherche.Tableau)
                ? ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
                {
                    var agent = await droits.AppelantAsync(http, commune, cn, ct);
                    var corrections = agent is not null && await AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct);
                    return Results.Ok(await LectureCommandesWeb.LireTableauAsync(cn, recherche, greffe, ct, corrections));
                })
                : Task.FromResult(Results.Json(new { motif = $"Tableau inconnu : « {recherche.Tableau} »." }, statusCode: StatusCodes.Status400BadRequest)))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        // Les dossiers et les non-inscrits les plus vraisemblables d'une commande que l'automate n'a pas rattachée, et ceux que l'agent cherche dans son champ
        // (PropositionsCommandesWeb.cs) : lus, jamais retenus d'office.
        routes.MapPost(RoutesCommandesWeb.Propositions, (string greffe, RecherchePropositions recherche, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await PropositionsCommandesWeb.LireAsync(cn, recherche, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        // Ce que l'automate ferait de ces commandes, sans rien écrire (lot 2 du plan « Jarvitel agit dans RIG ») : Jarvitel le montre à l'agent,
        // qui valide lui-même par la route Valider. Une lecture : le réglage de l'automate n'y est pas lu.
        routes.MapPost(RoutesTraitementCommandesWeb.Preparer, (string greffe, PreparationCommandesWeb demande, CatalogueGreffes c, OptionsCourriels courriels,
                                                                HttpContext http, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } agent
                    || !await AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct))
                    return Results.Json(new { motif = AdressesCommandesWeb.AccesRefuse }, statusCode: StatusCodes.Status403Forbidden);
                return Results.Ok(await AutomateCommandesWeb.PreparerAsync(cn, greffe, demande, courriels.Production, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.MettreEnAttente, EcritureCommandesWeb.Ecran, nameof(EcritureCommandesWeb),
                              EcritureCommandesWeb.Gestes, EcritureCommandesWeb.JouerAsync);
        GesteFaitMain.PublierPourGreffe(routes, RoutesTraitementCommandesWeb.Valider, EcritureCommandesWeb.Ecran, nameof(EcritureCommandesWeb),
                                       EcritureCommandesWeb.Gestes, (g, code, ct) => EcritureCommandesWeb.ValiderAsync(g, code, ct, commun),
                                       EcritureCommandesWeb.ApresTraitementAsync);
        // Rejeter (lot 1 du plan « Commandes web : parité complète avec NéoRIG à jour ») : le courriel à Infogreffe part APRÈS le rejet validé.
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.Rejeter, EcritureCommandesWeb.Ecran, nameof(RejetCommandesWeb),
                              EcritureCommandesWeb.Gestes, RejetCommandesWeb.JouerAsync, async (fait, ct) =>
                              {
                                  var rejet = await RejetCommandesWeb.NotifierAsync(fait, ct);
                                  return await EcritureCommandesWeb.ApresTraitementAsync(fait with { Resultat = rejet }, ct);
                              });
        // « Créer le non-inscrit » d'une commande sans débiteur, déclenché par l'agent après confirmation (lot 2 du plan-0bad6f9f) : repris s'il
        // porte déjà ce SIREN, sinon créé comme NéoRIG (CreationNonInscritCommandesWeb.cs).
        GesteFaitMain.Publier(routes, RoutesTraitementCommandesWeb.CreerNonInscrit, EcritureCommandesWeb.Ecran, nameof(CreationNonInscritCommandesWeb),
                              CreationNonInscritCommandesWeb.Gestes, CreationNonInscritCommandesWeb.JouerAsync);
        // Les documents de la validation (lot 2 du même plan) : les réglages d'envoi lus, et « Garder par défaut » (EnvoisCommandesWeb.cs).
        routes.MapGet(RoutesEnvoisCommandesWeb.Reglages, (string greffe, CatalogueGreffes c, OptionsCourriels courriels, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await EnvoisCommandesWeb.LireAsync(cn, courriels.Production, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, RoutesEnvoisCommandesWeb.GarderImprimante, EcritureCommandesWeb.Ecran, nameof(EnvoisCommandesWeb),
                              [TypeGeste.Agir], EnvoisCommandesWeb.GarderAsync);
        // « Lancer l'automate » (lot 1 du plan « Commandes web : automate de traitement ») : une passe au nom de l'automate, LANCÉE sur le
        // serveur et non attendue (AutomateCommandesWeb.Lancer : la requête ne l'annule pas, jamais deux à la fois) ; l'appelant doit être
        // un agent connu du greffe, comme pour un geste. Éteint (réglage du greffe) : 422, rien n'est lancé. Son état se relit par
        // RoutesTraitementCommandesWeb.Automate.
        routes.MapPost(RoutesTraitementCommandesWeb.LancerAutomate, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                                      BaseRig commune, AutomateCommandesWeb automate, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } agent
                    || !await AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct))
                    return Results.Json(new { motif = AdressesCommandesWeb.AccesRefuse }, statusCode: StatusCodes.Status403Forbidden);
                if (!await AutomateCommandesWeb.AllumeAsync(cn, ct))
                    return Results.Json(new ResultatGeste(false, AutomateCommandesWeb.Eteint), statusCode: StatusCodes.Status422UnprocessableEntity);
                return Results.Ok(automate.Lancer(greffe));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapGet(RoutesTraitementCommandesWeb.Automate, (string greffe, AutomateCommandesWeb automate) => Results.Ok(automate.Etat(greffe)))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        // La saisie au guichet (lot 3 du même plan) : créer, annuler, valider avec ses clients et sa facture, choisir le client
        // (GuichetCommandesWeb.cs) ; les clients cherchés et les personnes de la commande proposées, lus.
        GesteFaitMain.Publier(routes, RoutesGuichetCommandesWeb.Creer, EcritureCommandesWeb.Ecran, nameof(GuichetCommandesWeb),
                              GuichetCommandesWeb.GestesCreer, GuichetCommandesWeb.CreerAsync);
        GesteFaitMain.Publier(routes, RoutesGuichetCommandesWeb.Annuler, EcritureCommandesWeb.Ecran, nameof(GuichetCommandesWeb),
                              GuichetCommandesWeb.GestesAnnuler, GuichetCommandesWeb.AnnulerAsync);
        GesteFaitMain.Publier(routes, RoutesGuichetCommandesWeb.Valider, EcritureCommandesWeb.Ecran, nameof(GuichetCommandesWeb),
                              GuichetCommandesWeb.GestesValider, GuichetCommandesWeb.ValiderAsync);
        GesteFaitMain.Publier(routes, RoutesGuichetCommandesWeb.ChoisirClient, EcritureCommandesWeb.Ecran, nameof(GuichetCommandesWeb),
                              GuichetCommandesWeb.GestesClient, GuichetCommandesWeb.ChoisirClientAsync);
        routes.MapGet(RoutesGuichetCommandesWeb.Clients, (string greffe, string? texte, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await GuichetCommandesWeb.RechercherClientsAsync(cn, texte, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        routes.MapGet(RoutesGuichetCommandesWeb.Propositions, (string greffe, int? dossier, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await GuichetCommandesWeb.ProposerAsync(cn, dossier, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
