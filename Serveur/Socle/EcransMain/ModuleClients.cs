using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Clients » (PROC_GCLIENT) et « Fiche client » (PROC_FCLIENT) : la route du geste « Valider » la fiche d'un client (EcritureClients.cs).
/// Les lectures restent RoutesClients.Clients et RoutesClients.Fiche (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du
/// parcours complet », lot 12, 28/11/2026.
/// </summary>
internal sealed class ModuleClients : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => GesteFaitMain.Publier(routes, RoutesClients.Enregistrer, EcritureClients.Ecran, nameof(EcritureClients), EcritureClients.Gestes,
                                 EcritureClients.JouerAsync);
}
