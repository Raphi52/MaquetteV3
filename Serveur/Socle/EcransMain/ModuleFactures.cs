using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Factures » (PROC_FACTURE) : la route du geste « Valider » la facture d'une demande tarifée (EcritureFactures.cs). La lecture reste
/// RoutesFactures.Demande (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026.
/// </summary>
internal sealed class ModuleFactures : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => GesteFaitMain.Publier(routes, RoutesFactures.Facturer, EcritureFactures.Ecran, nameof(EcritureFactures), EcritureFactures.Gestes,
                                 EcritureFactures.JouerAsync);
}
