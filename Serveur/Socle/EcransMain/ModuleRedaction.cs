using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Les routes propres a « Rédaction d'une décision » (PROC_REDA) apres le lot 20 : le geste « valider la décision »
/// (EcritureRedaction.cs), le geste « imprimer la minute seule », « impression légale », « remettre la décision » et ses destinataires (MinuteRedaction.cs) et les valeurs de ses listes. Sa lecture reste dans ModuleEcransMain (lot 10). Plan « parcours complet », lot 8, 28/11/2026.
/// </summary>
internal sealed class ModuleRedaction : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(ValidationDecision.Listes, (string greffe, CatalogueGreffes c, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn => Results.Ok(await EcritureRedaction.ListesAsync(cn, ct))))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
        GesteFaitMain.Publier(routes, ValidationDecision.Valider, EcritureRedaction.Ecran, nameof(EcritureRedaction), EcritureRedaction.Gestes, EcritureRedaction.JouerAsync);
        GesteFaitMain.Publier(routes, ValidationDecision.ImprimerMinute, EcritureRedaction.Ecran, nameof(MinuteRedaction), MinuteRedaction.Gestes, MinuteRedaction.JouerAsync);
        GesteFaitMain.Publier(routes, ValidationDecision.ImprimerLegale, EcritureRedaction.Ecran, nameof(MinuteRedaction), MinuteRedaction.Gestes, MinuteRedaction.ImprimerLegaleAsync);
        GesteFaitMain.Publier(routes, RemiseDecision.Remettre, EcritureRedaction.Ecran, nameof(MinuteRedaction), MinuteRedaction.Gestes, MinuteRedaction.RemettreAsync);
        // Une lecture : jouee dans une transaction jamais validee, parce que la liste des destinataires se lit par le geste (EditionsEvenementV2.ListeAsync).
        routes.MapGet(RemiseDecision.DestinatairesDe, (string greffe, int id, CatalogueGreffes c, DistributeurNumeros numeros, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
                var lecture = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()), new Appelant(0, "", "", false, false, false), DateTime.Now, numeros);
                return Results.Ok(await MinuteRedaction.DestinatairesAsync(lecture, id, ct));
            }))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
