using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

// fix-ok: lot 14 (SED-008), fichier neuf ; retouches sur causes mesurees : error CS0103 (EditionsEtatsV2 sans son using), puis CS0104 dans
// CommandesWebCheck (EnvoiDocument existait deja dans RigV3.Contrats.EcransMain : le corps des gestes s'appelle EnvoiParCourriel).

/// <summary>
/// L'ENVOI DES DOCUMENTS PAR COURRIEL (SED-008, lot 14 du plan-78e3a1ea) : le service (<see cref="EnvoiDesDocuments"/>), le passage de la file a
/// intervalle (<see cref="PassageEnvoiDocuments"/>) et quatre routes (<see cref="RoutesEnvoiDocuments"/>) -- envoyer, relancer, annuler, passer
/// la file. Chacune porte le greffe dans son adresse et <see cref="PolitiquesSocle.AgentAdmis"/> (401, 403, 404, 503 par la politique) ; la base
/// du greffe s'ouvre par le catalogue commun, jamais autrement ; l'agent, identifie dans la base de CE greffe, doit avoir la fonction de RIG v2
/// de la File des editions (POOL_EDIT, ServiceDroits.VerifierAsync) : sans elle, 403 et rien n'est ecrit ni envoye. Un geste ecrit dans UNE
/// transaction, au journal des gestes (JournalGestes.EcrireAsync, famille « demande »).
/// </summary>
internal sealed class ModuleEnvoiDocuments : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        // L'horloge du serveur, lue a l'heure de chaque greffe (SED-015) ; un banc pose la sienne avant les modules (TryAdd ne la remplace pas).
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp => OptionsEnvoiDocuments.Lire(configuration, sp.GetRequiredService<OptionsCourriels>()));
        services.AddSingleton<EnvoiDesDocuments>();
        services.AddSingleton<PassageEnvoiDocuments>();
        services.AddHostedService(sp => sp.GetRequiredService<PassageEnvoiDocuments>());
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesEnvoiDocuments.Envoyer, (string greffe, EnvoiParCourriel demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, EnvoiDesDocuments envoi, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, horloge, greffe, (cn, moi, maintenant) => envoi.EnvoyerAsync(cn, greffe, moi, demande, maintenant, ct), ct));

        groupe.MapPost(RoutesEnvoiDocuments.Relancer, (string greffe, EnvoiParCourriel demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, EnvoiDesDocuments envoi, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, horloge, greffe, (cn, moi, maintenant) => envoi.RelancerAsync(cn, greffe, moi, demande, maintenant, ct), ct));

        groupe.MapPost(RoutesEnvoiDocuments.Annuler, (string greffe, EnvoiParCourriel demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, EnvoiDesDocuments envoi, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, horloge, greffe, (cn, moi, maintenant) => envoi.AnnulerAsync(cn, moi, demande, maintenant, ct), ct));

        groupe.MapPost(RoutesEnvoiDocuments.Passage, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                      EnvoiDesDocuments envoi, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                return Results.Ok(await envoi.PasserAsync(greffe, maintenant, ct));
            }));
    }

    /// <summary>Un geste : l'agent, son droit, puis le geste a l'heure du greffe (SED-015 CA05) ; 200 fait, 422 refuse (rien d'ecrit ni
    /// d'envoye), 403 sans droit, 409 pour un greffe sans fuseau.</summary>
    private static Task<IResult> Geste(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, TimeProvider horloge, string greffe,
                                       Func<SqlConnection, Appelant, DateTime, Task<ResultatGeste>> jouer, CancellationToken ct)
        => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
            if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
            if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
            var resultat = await jouer(cn, moi, maintenant);
            return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
        });

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, RoutesEnvoiDocuments.Fonction, ct)).Autorise
            ? null
            : Results.Json(new RefusGreffe(EditionsEtatsV2.NonAutorise(RoutesEnvoiDocuments.Fonction)), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new RefusGreffe("Agent inconnu dans la base de ce greffe."), statusCode: StatusCodes.Status403Forbidden);
}

/// <summary>
/// LE PASSAGE DE LA FILE A INTERVALLE, ce que la tache planifiee de RIG v2 fait avec EditionLot2EmettreMails : toutes les
/// <see cref="OptionsEnvoiDocuments.IntervalleMinutes"/> minutes (eteint a 0, le defaut hors production), un passage par greffe du catalogue
/// (<see cref="EnvoiDesDocuments.PasserAsync"/>), a l'heure de CE greffe (SED-015 CA05). Un greffe dont la base ne repond pas, ou sans fuseau
/// au catalogue, est note au journal du serveur et n'arrete pas les autres.
/// </summary>
public sealed class PassageEnvoiDocuments(OptionsEnvoiDocuments options, EnvoiDesDocuments envoi, CatalogueGreffes catalogue, TimeProvider horloge,
                                          ILogger<PassageEnvoiDocuments> journal) : BackgroundService
{
    /// <summary>L'evenement de journal d'un greffe dont la file n'a pas pu passer.</summary>
    public static readonly EventId EvenementPassageImpossible = new(51064, "PassageEnvoiDocumentsImpossible");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.IntervalleMinutes <= 0) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMinutes(options.IntervalleMinutes), stoppingToken); }
            catch (OperationCanceledException) { return; }
            try
            {
                foreach (var fiche in await catalogue.ListerAsync(stoppingToken))
                {
                    try
                    {
                        var bilan = await envoi.PasserAsync(fiche.Code, HorlogeGreffe.Maintenant(fiche, horloge), stoppingToken);
                        if (bilan.Groupes > 0 || bilan.Relances > 0)
                            journal.LogInformation("Envoi des documents du greffe {Greffe} : {Envoyes} parti(s), {Erreurs} en echec, {Relances} relance(s).",
                                                   fiche.Code, bilan.Envoyes, bilan.Erreurs, bilan.Relances);
                    }
                    catch (Exception e) when (e is BaseGreffeInjoignable or GreffeInconnu or SansFuseau or SqlException)
                    {
                        journal.LogError(EvenementPassageImpossible, e, "Envoi des documents du greffe {Greffe} impossible : {Cause}", fiche.Code, e.Message);
                    }
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                journal.LogError(EvenementPassageImpossible, e, "Envoi des documents impossible (catalogue des greffes) : {Cause}", e.Message);
            }
        }
    }
}
