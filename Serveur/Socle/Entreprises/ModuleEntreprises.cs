using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Entreprises;

/// <summary>
/// TRA-015, LES ENTREPRISES DU GREFFE (plan « Reconstruction de RIG — phase 3 », lot 10) : les routes de <see cref="RoutesEntreprises"/>,
/// dans la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async), pour un agent admis (PolitiquesSocle.AgentAdmis)
/// reconnu dans CETTE base. Lire (rechercher, fiche) ne demande aucune fonction ; chaque geste exige la fonction de RIG v2 de son
/// processus (ServiceDroits.VerifierAsync : RCS_RAPP, RCS_DISS, XENTREP), 403 sinon (« Vous n'êtes pas autorisé à exécuter le processus
/// 'X'. », FormRigClientAccueil.cs:1946). Un geste s'écrit dans UNE transaction avec sa ligne du journal des gestes ; un refus de RIG v2
/// = 422 avec son motif, rien d'écrit. Un geste est daté à l'heure du greffe (HorlogeGreffe, SED-015 : le nom qu'il ajoute à une personne
/// date de ce jour-là), 409 sans elle. Les règles : GestesEntreprises.cs.
/// </summary>
internal sealed class ModuleEntreprises : IModuleServeur
{
    /// <summary>L'écran inscrit au journal quand la demande n'en nomme pas.</summary>
    public const string EcranParDefaut = "Entreprises";

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesEntreprises.Rechercher, (string greffe, RechercheEntreprisesDuGreffe q, HttpContext http, CatalogueGreffes c,
                                                      ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await LectureEntreprises.RechercherAsync(cn, q.Texte, ct));
            }));

        groupe.MapPost(RoutesEntreprises.Fiche, (string greffe, EntrepriseVisee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                 BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return await LectureEntreprises.FicheAsync(cn, null, q.Id, ct) is { } fiche
                    ? Results.Ok(fiche)
                    : Results.NotFound(new { motif = GestesEntreprises.MessageEntrepriseIntrouvable(q.Id) });
            }));

        Geste<DemandeRapprochement>(groupe, RoutesEntreprises.Rapprocher, RoutesEntreprises.FonctionRapprocher, d => d.Ecran,
            GestesEntreprises.RapprocherAsync);
        Geste<DemandeDissociation>(groupe, RoutesEntreprises.Dissocier, RoutesEntreprises.FonctionDissocier, d => d.Ecran,
            GestesEntreprises.DissocierAsync);
        Geste<CorrectionEntreprise>(groupe, RoutesEntreprises.Corriger, RoutesEntreprises.FonctionCorriger, d => d.Ecran,
            GestesEntreprises.CorrigerAsync);
    }

    /// <summary>Une route de geste : l'agent, sa fonction, puis le geste et son journal dans une transaction, la fiche relue.</summary>
    private static void Geste<T>(RouteGroupBuilder groupe, string route, string fonction, Func<T, string?> ecran,
                                 Func<GesteEnCours, T, CancellationToken, Task<IssueEntreprise>> geste)
        => groupe.MapPost(route, (string greffe, T demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                  TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (!(await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise)
                    return Results.Json(new ResultatEntreprise(false, $"Vous n'êtes pas autorisé à exécuter le processus '{fonction}'.", null, []),
                                        statusCode: StatusCodes.Status403Forbidden);
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var issue = await JouerAsync(cn, moi, ecran(demande), (tx, j) => geste(
                    new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Confirmer, [], new Dictionary<string, string>()), moi, maintenant, new DistributeurNumeros()),
                    demande, j), ct);
                var fiche = issue.IdEntreprise is { } id ? await LectureEntreprises.FicheAsync(cn, null, id, ct) : null;
                var resultat = new ResultatEntreprise(issue.Fait, issue.Message, fiche, issue.Avertissements ?? []);
                return issue.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
            }));

    /// <summary>
    /// Joue <paramref name="geste"/> dans UNE transaction : refusé, tout est annulé ; écrit, sa ligne va au journal des gestes de la base
    /// du greffe (famille « entreprise », avant et après) DANS la transaction, puis elle est validée. Rien de changé : rien au journal.
    /// </summary>
    private static async Task<IssueEntreprise> JouerAsync(SqlConnection cn, Appelant moi, string? ecran,
                                                          Func<SqlTransaction, CancellationToken, Task<IssueEntreprise>> geste, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            var issue = await geste(tx, ct);
            if (!issue.Fait)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return issue;
            }
            if (issue.Verbe is { } verbe)
                await JournalGestes.EcrireAsync(cn, tx, moi, string.IsNullOrWhiteSpace(ecran) ? EcranParDefaut : ecran, "entreprise", issue.Objet!,
                                                issue.IdObjet, verbe, issue.Avant, issue.Apres, ct);
            await tx.CommitAsync(ct);
            return issue;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await travail(cn);
    }
}
