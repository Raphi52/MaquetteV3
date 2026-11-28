using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Comptabilisation » (PROC_COMPTABILISATION) : la route du geste « Comptabiliser » les factures des journées cochées
/// (EcritureComptabilisation.cs). La lecture reste RoutesComptabilisation.Journees (ModuleEcransMain). Plan « RIG v3 complet, mesuré par
/// le banc du parcours complet », lot 12, 28/11/2026.
/// </summary>
internal sealed class ModuleComptabilisation : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => GesteFaitMain.Publier(routes, RoutesComptabilisation.Comptabiliser, EcritureComptabilisation.Ecran, nameof(EcritureComptabilisation),
                                 EcritureComptabilisation.Gestes, EcritureComptabilisation.JouerAsync);
}
