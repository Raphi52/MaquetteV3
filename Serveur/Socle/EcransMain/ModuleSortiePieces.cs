using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EnvoiDocuments;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Impression;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Imprimer et envoyer par mail les pièces d'un dossier du greffe depuis sa page (SortiePieces.cs) : l'agent admis, connu de la base du greffe, et porteur
/// de la fonction de RIG v2 dont l'écran montre ces pièces (dossier RCS : VGED ; affaire du tribunal : VJUD).</summary>
internal sealed class ModuleSortiePieces : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesSortiePieces.Choix, (string greffe, bool? affaire, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, IImprimantePhysique imprimante,
                                                  CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                var (moi, refus) = await AgentAsync(http, droits, commune, cn, affaire == true, ct);
                return moi is null ? refus! : Results.Ok(await SortiePieces.ChoixAsync(cn, moi.EstAmitel, ct) with { ImpressionSimulee = imprimante.Simulee });
            }));

        groupe.MapPost(RoutesSortiePieces.Imprimer, (string greffe, ImpressionPieces demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                     DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                var (moi, refus) = await AgentAsync(http, droits, commune, cn, demande.Affaire, ct);
                if (moi is null) return refus!;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var contexte = new ImprimeurGroupes.Contexte(imprimante, await ModuleImpression.PaperCutActifAsync(commune, greffe, ct));
                var (lues, absentes) = await SortiePieces.LireAsync(cn, demande.Pieces, maintenant, ct);
                return Reponse(await JouerAsync(cn, "Imprimer", (g, jeton) => SortiePieces.ImprimerAsync(g, greffe, demande, lues, absentes, contexte, jeton), moi, maintenant, numeros, ct));
            }));

        groupe.MapPost(RoutesSortiePieces.Envoyer, (string greffe, EnvoiPieces demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                    DistributeurNumeros numeros, EnvoiDesDocuments envoi, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                var (moi, refus) = await AgentAsync(http, droits, commune, cn, demande.Affaire, ct);
                if (moi is null) return refus!;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var (lues, absentes) = await SortiePieces.LireAsync(cn, demande.Pieces, maintenant, ct);
                var courriels = new List<SortiePieces.Courriel>();
                var prepare = await JouerAsync(cn, "Envoyer par mail", (g, jeton) => SortiePieces.PreparerAsync(g, demande, lues, absentes, courriels, jeton), moi, maintenant, numeros, ct);
                return Reponse(prepare.Fait ? await SortiePieces.PartirAsync(envoi, cn, greffe, moi, prepare, courriels, lues.Count, maintenant, ct) : prepare);
            }));
    }

    private static async Task<(Appelant? Moi, IResult? Refus)> AgentAsync(HttpContext http, ServiceDroits droits, BaseRig commune, SqlConnection cn, bool affaire, CancellationToken ct)
    {
        if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return (null, Interdit("Agent inconnu dans la base de ce greffe."));
        var fonction = RoutesSortiePieces.FonctionPour(affaire);
        return (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise ? (moi, null) : (null, Interdit(EditionsEtatsV2.NonAutorise(fonction)));
    }

    private static Task<ResultatGeste> JouerAsync(SqlConnection cn, string nom, Func<GesteEnCours, CancellationToken, Task<IssueGeste>> jouer, Appelant moi, DateTime maintenant,
                                                  DistributeurNumeros numeros, CancellationToken ct)
        => EcrivainsEcrans.JouerAsync(SortiePieces.Ecran, nameof(SortiePieces), jouer, cn, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()) { Nom = nom },
                                      moi, maintenant, numeros, ct);

    private static IResult Interdit(string motif) => Results.Json(new RefusGreffe(motif), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Reponse(ResultatGeste r) => r.Fait ? Results.Ok(r) : Results.Json(r, statusCode: StatusCodes.Status422UnprocessableEntity);
}
