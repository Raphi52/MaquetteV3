using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La route des EDITIONS EN ATTENTE d'une affaire (panneau Editions de la vue du dossier) : GET RoutesEditionsAttente.Editions, lue
/// par LecteurEditionsAttente.cs dans la base V3 du greffe de l'adresse, ouverte par le catalogue commun (aucun repli sur une autre
/// base) ; l'agent y est admis (PolitiquesSocle.AgentAdmis). Plan-8b84ee34, lot 1, 03/12/2026. Serveur/Program.cs ne porte aucune
/// route : les modules sont trouves par reflexion (ServeurRig.Decouvrir) ; l'enregistrement des changements (lot 2) publie la sienne ici.
/// </summary>
internal sealed class ModuleEditionsAttente : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapGet(RoutesEditionsAttente.Editions, (string greffe, string? numero, string? siren, CatalogueGreffes c, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await LecteurEditionsAttente.LireAsync(cn, numero, siren, ct))))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);
}
