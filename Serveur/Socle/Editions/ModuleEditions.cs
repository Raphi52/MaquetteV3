using System.Globalization;
using Microsoft.Data.SqlClient;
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
/// Les routes des editions, deux jeux reunis le 20/12/2026 (lot 22 du plan-78e3a1ea, docs/reconstruction/phase-3-reunion-origin.md) sans
/// que l'un remplace l'autre : choisir le point d'entree des documents revient a l'utilisateur.
///
/// 1. La route de PRODUCTION DES DOCUMENTS (SED-001 et SED-002, lot 1 du plan-78e3a1ea) : POST RoutesEditions.Produire, sur la base V3 du greffe
/// de l'adresse ouverte par le catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis) et porteur de la fonction de RIG v2
/// RoutesEditions.Fonction (POOL_EDIT, le pool d'edition des demandes). Les documents sont produits par MoteurEditions.ProduireAsync
/// dans la transaction d'un geste, trace au journal des gestes (EcrivainsEcrans.JouerAsync, comme ModuleEditionsAttente).
///
/// 2. LES EDITIONS DE RIG v2 QUE LA V3 FABRIQUE, en PDF, depuis la base du greffe (lot 4 du plan-72560f4a). Lecture seule, agent admis :
///   - GET /editions/{greffe}/bordereau-lrar/{groupe}?date=aaaa-mm-jj : le bordereau des lettres recommandees avec AR d'un groupe d'impression
///     (BordereauLrar, maquette BordLRAR.rpt) ; sans date, celle du jour ;
///   - GET /editions/{greffe}/releve-compte-pc/{client}?payeur=&amp;partiel=&amp;au=aaaa-mm-jj&amp;lettre=&amp;titre= : le releve de compte PC
///     (ReleveComptePc, maquette Expresso_RelCptePC.rpt) ; sans payeur, celui de la PC ; arrete au jour ; lettre « 0 » sans lettre d'envoi.
/// L'avis d'admission (AvisAdmissionCreance) s'ouvre par le document de son edition (MaquettesV3, appele par ApercuEtatV2).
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

        routes.MapGet("/editions/{greffe}/bordereau-lrar/{groupe}", async (string greffe, string groupe, DateTime? date, CatalogueGreffes c,
                                                                          CancellationToken ct) =>
            await SurLaBase(c, greffe, ct, async cn => await BordereauLrar.PdfAsync(cn, groupe, (date ?? DateTime.Today).Date, ct) is { } pdf
                ? Results.File(pdf, "application/pdf", $"bordereau-lrar-{groupe}.pdf")
                : Results.NotFound(new { motif = $"Le groupe d'impression {groupe} n'a aucune lettre recommandée dans la base du greffe {greffe}." })))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapGet("/editions/{greffe}/releve-compte-pc/{client:int}", async (string greffe, int client, int? payeur, bool? partiel, DateTime? au,
                                                                                 string? lettre, string? titre, CatalogueGreffes c, CancellationToken ct) =>
        {
            var demande = new ReleveComptePc.Demande(client, payeur, partiel ?? false, (au ?? DateTime.Today).Date, lettre ?? "0",
                titre is { Length: > 0 } ? titre : partiel == true ? "Relevé partiel" : "Relevé de compte PC");
            return await SurLaBase(c, greffe, ct, async cn => await ReleveComptePc.PdfAsync(cn, demande, ct) is { } pdf
                ? Results.File(pdf, "application/pdf", $"releve-compte-pc-{client.ToString(CultureInfo.InvariantCulture)}.pdf")
                : Results.NotFound(new { motif = $"Aucun client ne porte l'identifiant {client} dans la base du greffe {greffe}." }));
        }).RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> faire)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await faire(cn);
    }
}
