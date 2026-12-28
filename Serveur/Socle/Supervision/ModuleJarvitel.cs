using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Supervision;

/// <summary>Il n'existe aucune route agent. L'exploitation garde ses deux politiques de Supervision.</summary>
internal sealed class ModuleJarvitel : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<PiloteJarvitel>();

    public void Brancher(IEndpointRouteBuilder routes)
    {
        if (routes.ServiceProvider.GetRequiredService<PiloteJarvitel>().Suivis is null) return;

        routes.MapGet(RoutesJarvitel.Fils, (HttpContext h, PiloteJarvitel pilote) =>
            Acceder(h, pilote, (f, compte, greffe) => Results.Ok(f.MesEchanges(compte, greffe))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapGet(RoutesJarvitel.Fil, (string suivi, HttpContext h, PiloteJarvitel pilote) =>
            Acceder(h, pilote, (f, compte, greffe) => f.Echange(suivi, compte, greffe) is { } e
                ? Results.Ok(e) : Results.NotFound()))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesJarvitel.Fil, (string suivi, ComplementJarvitel demande, HttpContext h, PiloteJarvitel pilote) =>
            Acceder(h, pilote, (f, compte, greffe) => f.Completer(suivi, compte, greffe, demande) is { } e
                ? Results.Ok(e) : Results.NotFound()))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    private static IResult Acceder(HttpContext h, PiloteJarvitel pilote,
        Func<SuivisJarvitel, string, string, IResult> action)
    {
        if (!pilote.Autorise(h) || ServiceIdentite.GreffeDe(h) is not { } greffe) return Results.NotFound();
        h.Response.Headers.CacheControl = "no-store";
        try { return action(pilote.Suivis!, ServiceIdentite.CompteDe(h.User)!, greffe); }
        catch (ArgumentException) { return Results.BadRequest(new RefusGreffe("Complément invalide.")); }
        catch (ConflitJarvitel) { return Results.Conflict(new RefusGreffe("Actualisez le suivi.")); }
    }
}

/// <summary>Activation explicite sur une base d'essai locale dédiée. Ne touche pas au disque au démarrage.</summary>
public sealed class PiloteJarvitel
{
    public SuivisJarvitel? Suivis { get; }

    public PiloteJarvitel(IHostEnvironment environnement, IConfiguration configuration, BaseRig commune)
    {
        if (environnement.IsDevelopment() && configuration[RoutesJarvitel.Variable] is { Length: > 0 } dossier &&
            EstBaseDuPilote(commune.Connexion) && SuivisJarvitel.DossierValide(dossier))
            Suivis = new SuivisJarvitel(dossier);
    }

    // Même format que BaseJetable.CreerAsync : nom du banc (40 signes), horodatage UTC, suffixe aléatoire.
    private static bool EstBaseDuPilote(string? chaine)
        => chaine is not null && BaseJetable.EstServeurLocal(chaine) &&
           Regex.IsMatch(new SqlConnectionStringBuilder(chaine).InitialCatalog,
               @"\A" + Regex.Escape(BaseJetable.Prefixe) + @"Jarvitel[A-Za-z0-9]{0,32}_[0-9]{8}_[0-9]{6}_[0-9a-f]{8}\z");

    public bool Autorise(HttpContext h) => Suivis is not null &&
        h.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip) &&
        RoutesJarvitel.CompteDeTest(ServiceIdentite.CompteDe(h.User));

    // Les deux POST communs acceptent une session avant ouverture du greffe. Le greffe déclaré
    // n'est pas une habilitation. Contrôler exactement la connexion qui sera ouverte.
    internal static async Task<bool> AdmisAsync(IServiceProvider services, string compte, string greffe, CancellationToken ct)
    {
        var catalogue = services.GetRequiredService<CatalogueGreffes>();
        var fiche = await catalogue.LireAsync(greffe, ct);
        if (fiche is null) return false;
        string connexion;
        try { connexion = catalogue.ConnexionBase(fiche.Serveur, fiche.BaseV3, fiche.Code); }
        catch (BaseGreffeInjoignable) { return false; }   // un serveur distant n'est jamais celui du pilote
        if (!EstBaseDuPilote(connexion)) return false;
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        return (await services.GetRequiredService<ServiceIdentite>().IdentifierAsync(cn, compte, ct)).Admis;
    }

    internal static async Task RattacherAsync(HttpContext h, DefautSignale defaut)
    {
        if (defaut.CodeGreffe is not { Length: > 0 and <= 20 } greffe) return;
        try
        {
            var pilote = h.RequestServices.GetService<PiloteJarvitel>();
            if (pilote is null || !pilote.Autorise(h)) return;
            using var delai = CancellationTokenSource.CreateLinkedTokenSource(h.RequestAborted);
            delai.CancelAfter(TimeSpan.FromSeconds(3));
            var ct = delai.Token;
            if (!await AdmisAsync(h.RequestServices, defaut.Compte!, greffe, ct)) return;
            if (defaut.DerniereErreur is not null)
                await h.RequestServices.GetRequiredService<DetectionJarvitel>().RattacherAsync(defaut, ct);
            else pilote.Suivis!.Signaler(defaut);
        }
        catch (Exception e)
        {
            // L'INSERT SOC-022 est déjà validé. Un échec ici ne doit surtout pas faire réémettre le défaut.
            h.RequestServices.GetRequiredService<ILogger<PiloteJarvitel>>()
                .LogWarning("Jarvitel indisponible après le signalement {Suivi} ({Type})", defaut.Suivi, e.GetType().Name);
        }
    }
}
