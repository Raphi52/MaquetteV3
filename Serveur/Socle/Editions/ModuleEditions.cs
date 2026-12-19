using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES EDITIONS DE RIG v2 QUE LA V3 FABRIQUE, en PDF, depuis la base du greffe (lot 4 du plan-72560f4a). Lecture seule, agent admis :
///   - GET /editions/{greffe}/bordereau-lrar/{groupe}?date=aaaa-mm-jj : le bordereau des lettres recommandees avec AR d'un groupe d'impression
///     (BordereauLrar, maquette BordLRAR.rpt) ; sans date, celle du jour ;
///   - GET /editions/{greffe}/releve-compte-pc/{client}?payeur=&amp;partiel=&amp;au=aaaa-mm-jj&amp;lettre=&amp;titre= : le releve de compte PC
///     (ReleveComptePc, maquette Expresso_RelCptePC.rpt) ; sans payeur, celui de la PC ; arrete au jour ; lettre « 0 » sans lettre d'envoi.
/// L'avis d'admission (AvisAdmissionCreance) s'ouvre par le document de son edition (MaquettesV3, appele par ApercuEtatV2).
/// </summary>
internal sealed class ModuleEditions : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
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
