using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Supervision;

/// <summary>Route commune, hors des routes de greffe. Les deux politiques s'appliquent aussi au POST direct.</summary>
internal sealed class ArbitragesJarvitel : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        if (routes.ServiceProvider.GetRequiredService<PiloteJarvitel>().Suivis is null) return;
        var groupe = routes.MapGroup(DecisionJarvitel.Route)
            .RequireAuthorization(PolitiquesSocle.AgentAdmis, PolitiquesSupervision.ExploitationAmitel);

        groupe.MapGet("", (HttpContext h, PiloteJarvitel pilote) =>
            Acceder(h, pilote, file => Results.Ok(file.Lister().Select(Intervention).ToArray())));

        groupe.MapPost("", (DecisionJarvitel demande, HttpContext h, PiloteJarvitel pilote) =>
            Acceder(h, pilote, file =>
                Results.Ok(Intervention(file.Decider(demande, ServiceIdentite.CompteDe(h.User)!)))));
    }

    private static InterventionJarvitel Intervention(DossierJarvitel d)
        => new(d.Suivi, d.Revision, d.Greffe, d.Origine, d.Etat, d.Messages, d.Carnet);

    private static IResult Acceder(HttpContext h, PiloteJarvitel pilote, Func<SuivisJarvitel, IResult> agir)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!pilote.Autorise(h)) return Results.NotFound();
        try { return agir(pilote.Suivis!); }
        catch (ArgumentException) { return Results.BadRequest(new RefusGreffe("Décision invalide ou contenu sensible.")); }
        catch (ConflitJarvitel) { return Results.Conflict(new RefusGreffe("Le suivi a changé. Actualisez le carnet.")); }
    }
}
