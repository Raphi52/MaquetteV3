using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Jarvitel;

/// <summary>
/// LA BOITE JARVITEL : le serveur RIG V3, point de rencontre entre l'application de l'agent et Autowin (plan-9741df71, lot 1,
/// decisions 1, 3, 4 et 6 ; mode d'emploi : docs/jarvitel-mains.md, « Le serveur, point de rencontre »). Adresses et echanges :
/// Contrats/Jarvitel/BoiteJarvitel.cs ; la base : <see cref="BoiteJarvitel"/> ; la cle du relais : <see cref="CleRelaisJarvitel"/>.
///
/// L'AGENT (PolitiquesSocle.AgentAdmis, comme les autres routes : 401 sans session, 403 compte refuse, 404 greffe hors catalogue,
/// 503 base du greffe muette). Il ne lit et ne vise que SES echanges : ceux de son compte (tel que la base du greffe l'enregistre)
/// dans le greffe de l'adresse. Ceux d'un autre n'existent pas pour lui (404), comme un numero inconnu.
///  - POST Messages : deposer (ouvre un echange s'il n'en nomme pas) ;
///  - GET Reponse : lire la reponse a un message, attente longue (25 s au plus), sinon « pas encore » ;
///  - GET Joignable : le relais s'est-il montre depuis moins de 60 s ?
///
/// LE RELAIS (cle de service, <see cref="FiltreCleRelaisJarvitel.ExigerCleRelaisJarvitel{TBuilder}"/>, sans session d'agent) :
/// prendre (attente longue), poser le fil Autowin d'un echange, poster la reponse, signe de vie. Tout appel admis du relais vaut
/// signe de vie. Ses routes lisent leur corps elles-memes, APRES la cle : aucun corps n'est lu sans elle.
/// </summary>
internal sealed class ModuleJarvitel : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<BoiteJarvitel>();
        services.TryAddSingleton<CleRelaisJarvitel>();
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var agent = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        agent.MapPost(RoutesBoiteJarvitel.Messages, async (string greffe, DepotJarvitel? depot, HttpContext http, ServiceIdentite identites,
                                                          BaseRig commune, BoiteJarvitel boite, CancellationToken ct) =>
        {
            if (RefusDepot(depot) is { } refus) return refus;
            if (await CompteAsync(http, identites, commune, ct) is not { } compte) return Results.Forbid();
            var (issue, echange, message) = await boite.DeposerAsync(compte, greffe, depot!.Session, depot.Echange, depot.Texte, depot.Capture, ct);
            return issue switch
            {
                IssueDepotJarvitel.EchangeInconnu => Results.NotFound(new RefusGreffe($"Aucun échange Jarvitel n° {depot.Echange} pour vous dans ce greffe.")),
                IssueDepotJarvitel.AutreSession => Results.Conflict(new RefusGreffe("Cet échange a été ouvert par une autre session de l'application : ouvrez-en un nouveau.")),
                _ => Results.Ok(new DepotJarvitelRecu(echange, message, boite.EtatRelais().Joignable)),
            };
        });

        agent.MapGet(RoutesBoiteJarvitel.Reponse, async (string greffe, long message, int? attente, HttpContext http, ServiceIdentite identites,
                                                         BaseRig commune, BoiteJarvitel boite, CancellationToken ct) =>
        {
            if (Attente(attente) is not { } delai) return Results.BadRequest(new RefusGreffe(AttenteRefusee));
            if (await CompteAsync(http, identites, commune, ct) is not { } compte) return Results.Forbid();
            http.Response.Headers.CacheControl = "no-store";
            return await boite.AttendreReponseAsync(compte, greffe, message, delai, ct) is { } reponse
                ? Results.Ok(reponse)
                : Results.NotFound(new RefusGreffe($"Aucun message Jarvitel n° {message} de vous dans ce greffe."));
        });

        agent.MapGet(RoutesBoiteJarvitel.Joignable, (HttpContext http, BoiteJarvitel boite) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(boite.EtatRelais());
        });

        var relais = routes.MapGroup(string.Empty).ExigerCleRelaisJarvitel();

        // L'attente est lue ici, apres la cle (un parametre lie par le cadre le serait avant le filtre).
        relais.MapGet(RoutesBoiteJarvitel.RelaisMessages, async (HttpContext http, BoiteJarvitel boite, CancellationToken ct) =>
        {
            boite.Vu();
            var demandee = http.Request.Query["attente"];
            int? attente = demandee.Count == 0 ? null : int.TryParse(demandee.ToString(), out var s) ? s : -1;
            if (Attente(attente) is not { } delai) return Results.BadRequest(new RefusGreffe(AttenteRefusee));
            var pris = await boite.AttendrePriseAsync(delai, ct);
            boite.Vu();
            return Results.Ok(pris);
        });

        relais.MapPut(RoutesBoiteJarvitel.RelaisFil, async (long echange, HttpContext http, BoiteJarvitel boite, CancellationToken ct) =>
        {
            boite.Vu();
            var (corps, illisible) = await LireAsync<FilDuRelais>(http, ct);
            if (illisible is not null) return illisible;
            if (RoutesIdentite.FilJarvitel(corps?.Fil) is not { } fil)
                return Results.BadRequest(new RefusGreffe("Fil Autowin illisible : « conv- » et 1 à 12 chiffres."));
            return await boite.PoserFilAsync(echange, fil, ct) switch
            {
                IssueRelaisJarvitel.Inconnu => Results.NotFound(new RefusGreffe($"Aucun échange Jarvitel n° {echange}.")),
                IssueRelaisJarvitel.Conflit => Results.Conflict(new RefusGreffe("Cet échange a déjà un autre fil, ou ce fil est celui d'un autre échange.")),
                _ => Results.NoContent(),
            };
        });

        relais.MapPost(RoutesBoiteJarvitel.RelaisReponse, async (long message, HttpContext http, BoiteJarvitel boite, CancellationToken ct) =>
        {
            boite.Vu();
            var (corps, illisible) = await LireAsync<ReponseDuRelais>(http, ct);
            if (illisible is not null) return illisible;
            if (string.IsNullOrWhiteSpace(corps?.Texte) || corps.Texte.Length > RoutesBoiteJarvitel.ReponseAuPlus)
                return Results.BadRequest(new RefusGreffe($"La réponse tient en 1 à {RoutesBoiteJarvitel.ReponseAuPlus} caractères."));
            return await boite.RepondreAsync(message, corps.Texte, ct) switch
            {
                IssueRelaisJarvitel.Inconnu => Results.NotFound(new RefusGreffe($"Aucun message d'agent n° {message}.")),
                IssueRelaisJarvitel.Conflit => Results.Conflict(new RefusGreffe($"Le message n° {message} a déjà sa réponse.")),
                _ => Results.NoContent(),
            };
        });

        relais.MapPost(RoutesBoiteJarvitel.RelaisVie, (BoiteJarvitel boite) =>
        {
            boite.Vu();
            return Results.NoContent();
        });
    }

    private const string AttenteRefusee = "attente : de 0 à 25 secondes.";

    /// <summary>L'attente longue demandee : absente = <see cref="RoutesBoiteJarvitel.AttenteAuPlus"/> ; null hors de 0..25 s.</summary>
    private static TimeSpan? Attente(int? secondes)
        => secondes switch
        {
            null => TimeSpan.FromSeconds(RoutesBoiteJarvitel.AttenteAuPlus),
            >= 0 and <= RoutesBoiteJarvitel.AttenteAuPlus => TimeSpan.FromSeconds(secondes.Value),
            _ => null,
        };

    /// <summary>Le refus d'un depot illisible (400), ou de capture trop grosse (413) ; null s'il est recevable.</summary>
    private static IResult? RefusDepot(DepotJarvitel? depot)
    {
        if (depot is null) return Results.BadRequest(new RefusGreffe("Le message est absent."));
        if (!RoutesBoiteJarvitel.SessionLisible(depot.Session))
            return Results.BadRequest(new RefusGreffe($"La session de l'application est illisible : 1 à {RoutesBoiteJarvitel.SessionAuPlus} lettres, chiffres, « . », « _ », « : » ou « - »."));
        if (string.IsNullOrWhiteSpace(depot.Texte) || depot.Texte.Length > RoutesBoiteJarvitel.TexteAuPlus)
            return Results.BadRequest(new RefusGreffe($"Le message tient en 1 à {RoutesBoiteJarvitel.TexteAuPlus} caractères."));
        if (depot.Capture is { } capture)
        {
            if (capture.Length > RoutesBoiteJarvitel.CaptureAuPlus)
                return Results.Json(new RefusGreffe("La capture dépasse 2 Mo."), statusCode: StatusCodes.Status413PayloadTooLarge);
            if (!RoutesBoiteJarvitel.EstPng(capture)) return Results.BadRequest(new RefusGreffe("La capture n'est pas une image PNG."));
        }
        return null;
    }

    /// <summary>Le compte de l'agent tel que la base du greffe l'enregistre (identite deja jugee par AgentAdmis pour cette requete).</summary>
    private static async Task<string?> CompteAsync(HttpContext http, ServiceIdentite identites, BaseRig commune, CancellationToken ct)
        => (await identites.DeLAppelantAsync(http, commune, ct)) is { Admis: true, Agent: { } agent } ? agent.CompteWindows : null;

    /// <summary>Le corps JSON d'une route du relais, lu APRES la cle ; ou le refus d'un corps illisible (400) ou pas en JSON (415).</summary>
    private static async Task<(T? Corps, IResult? Refus)> LireAsync<T>(HttpContext http, CancellationToken ct) where T : class
    {
        if (!http.Request.HasJsonContentType())
            return (null, Results.Json(new RefusGreffe("Corps attendu en JSON."), statusCode: StatusCodes.Status415UnsupportedMediaType));
        try { return (await http.Request.ReadFromJsonAsync<T>(ct), null); }
        catch (JsonException) { return (null, Results.BadRequest(new RefusGreffe("Corps JSON illisible."))); }
    }
}
