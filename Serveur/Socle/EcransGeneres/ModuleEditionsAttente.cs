using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La route des EDITIONS EN ATTENTE d'une affaire (panneau Editions de la vue du dossier) : GET RoutesEditionsAttente.Editions, lue
/// par LecteurEditionsAttente.cs dans la base V3 du greffe de l'adresse, ouverte par le catalogue commun (aucun repli sur une autre
/// base) ; l'agent y est admis (PolitiquesSocle.AgentAdmis). Plan-8b84ee34, lot 1, 03/12/2026. Serveur/Program.cs ne porte aucune
/// route : les modules sont trouves par reflexion (ServeurRig.Decouvrir).
/// Lot 2 : POST RoutesEditionsAttente.Enregistrer, les changements de l'agent ecrits par EcrivainEditionsAttente.cs dans la transaction
/// et le journal des gestes du socle (EcrivainsEcrans.JouerAsync d'un ecran fait main, comme GesteFaitMain.Publier, dont le corps est un
/// GesteEcran -- ici les changements types du contrat). Agent inconnu de la base du greffe : 403 ; refus de RIG v2 : 422, rien d'ecrit.
/// </summary>
internal sealed class ModuleEditionsAttente : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var reglages = ReglagesAnnuaireIdenum.Depuis(routes.ServiceProvider.GetRequiredService<IConfiguration>());
        // Un agent d'Amitel se voit proposer les imprimantes reservees a Amitel ; aux autres, elles sont montrees en rouge
        // (LecteurEditionsAttente.ImprimantesAsync). Un agent inconnu de la base du greffe lit comme un agent du greffe.
        routes.MapGet(RoutesEditionsAttente.Editions, (string greffe, string? numero, string? siren, HttpContext http, CatalogueGreffes c,
                                                       ServiceDroits droits, BaseRig commune, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   var amitel = await droits.AppelantAsync(http, commune, cn, ct) is { EstAmitel: true };
                   return Results.Ok(await LecteurEditionsAttente.LireAsync(cn, numero, siren, ct, estAmitel: amitel, avecTribunal: reglages is not null));
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesEditionsAttente.Enregistrer, (string greffe, ChangementsEditionsAttente changements, HttpContext http, CatalogueGreffes c,
                                                           ServiceDroits droits, BaseRig commune, DistributeurNumeros numeros, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi)
                       return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                   // Le geste du journal : les editions visees ; les changements eux-memes passent a l'ecrivain.
                   var geste = new GesteEcran(TypeGeste.Modifier,
                                              [.. (changements.Changements ?? []).Select(x => x.Id.ToString(CultureInfo.InvariantCulture))],
                                              new Dictionary<string, string>()) { Nom = "Valider" };
                   var resultat = await EcrivainsEcrans.JouerAsync(EcrivainEditionsAttente.Ecran, nameof(EcrivainEditionsAttente),
                       (g, jeton) => EcrivainEditionsAttente.JouerAsync(g, changements, jeton, reglages is null ? null
                           : (destinataire, j) => new AnnuaireIdenum().ChercherAsync(reglages, greffe, destinataire, j)), cn, geste, moi, DateTime.Now, numeros, ct);
                   return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
