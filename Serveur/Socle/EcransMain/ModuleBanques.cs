using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Gestion des banques » (PROC_GESTBANQ) : la route du geste « Valider » le détail d'une banque (EcritureBanques.cs). La lecture
/// reste RoutesBanques.Banques (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026.
/// </summary>
internal sealed class ModuleBanques : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => GesteFaitMain.Publier(routes, RoutesBanques.Enregistrer, EcritureBanques.Ecran, nameof(EcritureBanques), EcritureBanques.Gestes,
                                 EcritureBanques.JouerAsync);
}
