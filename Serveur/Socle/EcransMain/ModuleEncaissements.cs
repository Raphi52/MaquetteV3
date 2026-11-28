using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Encaissements » (PROC_ENCAISS) : la route du geste « Valider » une saisie d'encaissement (EcritureEncaissements.cs). La lecture reste
/// RoutesEncaissements.Depart (ModuleEcransMain). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026.
/// </summary>
internal sealed class ModuleEncaissements : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => GesteFaitMain.Publier(routes, RoutesEncaissements.Enregistrer, EcritureEncaissements.Ecran, nameof(EcritureEncaissements),
                                 EcritureEncaissements.Gestes, EcritureEncaissements.JouerAsync);
}
