using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// La route de PRODUCTION DES DOCUMENTS (SED-001 et SED-002, lot 1 du plan-78e3a1ea) : POST RoutesEditions.Produire, sur la base V3 du greffe
/// de l'adresse ouverte par le catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis) et porteur de la fonction de RIG v2
/// RoutesEditions.Fonction (POOL_EDIT, le pool d'edition des demandes). Les documents sont produits par MoteurEditions.ProduireAsync
/// dans la transaction d'un geste, trace au journal des gestes (EcrivainsEcrans.JouerAsync, comme ModuleEditionsAttente).
/// </summary>
internal sealed class ModuleEditions : IModuleServeur
{
    /// <summary>Le nom d'ecran du journal des gestes : celui du panneau des editions de l'affaire.</summary>
    internal const string Ecran = EcrivainEditionsAttente.Ecran;

    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapPost(RoutesEditions.Produire, (string greffe, DemandeProduction demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                 BaseRig commune, DistributeurNumeros numeros, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi)
                       return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                   if (await droits.VerifierAsync(http, commune, moi, RoutesEditions.Fonction, ct) is not { Autorise: true })
                       return Results.Json(new { motif = $"La production des documents demande la fonction {RoutesEditions.Fonction} (pool d'édition)." },
                                           statusCode: StatusCodes.Status403Forbidden);
                   var ids = demande.Ids ?? [];
                   if (ids.Length == 0 || ids.Length > RoutesEditions.MaxParAppel)
                       return Results.Json(new ResultatGeste(false, ids.Length == 0 ? "Aucune édition à produire."
                                                                                     : $"Au plus {RoutesEditions.MaxParAppel} éditions par envoi."),
                                           statusCode: StatusCodes.Status422UnprocessableEntity);
                   var geste = new GesteEcran(TypeGeste.Modifier, [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))],
                                              new Dictionary<string, string>()) { Nom = "Produire" };
                   var resultat = await EcrivainsEcrans.JouerAsync(Ecran, nameof(MoteurEditions),
                       (g, jeton) => MoteurEditions.ProduireAsync(g, greffe, ids, jeton), cn, geste, moi, DateTime.Now, numeros, ct);
                   return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }
}
