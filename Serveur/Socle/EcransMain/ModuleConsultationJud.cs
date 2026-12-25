using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Les routes propres a « Consultation judiciaire » (PROC_CJUD) apres le lot 20 : le geste « traiter l'enrolement »
/// (EcritureConsultationJud.cs). Sa lecture reste dans ModuleEcransMain (lot 6). Plan « parcours complet », lot 8, 28/11/2026.
/// </summary>
internal sealed class ModuleConsultationJud : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var commune = routes.ServiceProvider.GetRequiredService<BaseRig>();
        var journal = routes.ServiceProvider.GetRequiredService<ILogger<ModuleConsultationJud>>();
        GesteFaitMain.PublierPourGreffe(routes, RoutesConsultationJud.Traiter, EcritureConsultationJud.Ecran, nameof(EcritureConsultationJud), EcritureConsultationJud.Gestes,
            (geste, greffe, ct) => EcritureConsultationJud.JouerAsync(geste, async (id, jeton) =>
            {
                await using var cn = await commune.OuvrirAsync(jeton);
                return await AvocatsAcceptation.PiecesRecuesAsync(cn, greffe, id, jeton);
            }, journal, ct), EnrolementsSiteWeb.ConfirmerAsync);
    }
}
