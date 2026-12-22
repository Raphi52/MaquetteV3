using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.References;

/// <summary>
/// LES LISTES DE REFERENCE COMMUNES A TOUS LES DOMAINES (lot 4 du plan « Reconstruction de RIG — phase 3 » : TRA-022, TRA-023, TRA-024,
/// SED-019) : les routes de <see cref="RoutesReferences"/>, dans la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async), pour
/// un agent admis (PolitiquesSocle.AgentAdmis) identifie dans CETTE base. Lire une liste, la liste postale ou faire controler une adresse ne
/// demande aucune fonction (toute saisie de RIG v2 les lit) ; tenir une liste ou dupliquer un code exige la fonction de « Tables de
/// reference », GTABREF (ServiceDroits.VerifierAsync), et va au journal des gestes dans sa transaction. Un refus de RIG v2 = 422 avec son
/// motif, rien d'ecrit.
/// </summary>
internal sealed class ModuleReferences : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesReferences.Catalogue, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                    CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn => await droits.AppelantAsync(http, commune, cn, ct) is null
                ? Inconnu() : Results.Ok(await ReferencesCommunes.CatalogueAsync(cn, ct))));

        groupe.MapPost(RoutesReferences.Liste, (string greffe, ListeDemandee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                if (CatalogueReferences.Trouver(q.Liste) is null) return Results.BadRequest(new RefusGreffe(CatalogueReferences.Inconnue(q.Liste)));
                return Results.Ok(await ReferencesCommunes.ListeAsync(cn, null, q.Liste, q.Texte, q.AvecNonSaisissables, ct));
            }));

        groupe.MapPost(RoutesReferences.Communes, (string greffe, CommunesDemandees q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                   BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn => await droits.AppelantAsync(http, commune, cn, ct) is null
                ? Inconnu() : Results.Ok(await ReferencesCommunes.CommunesAsync(cn, null, q, greffe, ct))));

        groupe.MapPost(RoutesReferences.Controler, (string greffe, SaisieAdresseIdentite q, HttpContext http, CatalogueGreffes c,
                                                    ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn => await droits.AppelantAsync(http, commune, cn, ct) is null
                ? Inconnu() : Results.Ok(await ReferencesCommunes.ControlerAsync(cn, null, q, greffe, ct))));

        groupe.MapPost(RoutesReferences.Tenir, (string greffe, ValeurATenir q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } heure) return HorlogeGreffe.SansHeure(greffe);
                return Rendre(await JouerAsync(cn, moi, heure, (tx, maintenant) => TenueReferences.TenirAsync(cn, tx, moi, maintenant, q, ct), ct));
            }));

        groupe.MapPost(RoutesReferences.Dupliquer, (string greffe, CodeADupliquer q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                    BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } heure) return HorlogeGreffe.SansHeure(greffe);
                return Rendre(await JouerAsync(cn, moi, heure, (tx, _) => TenueReferences.DupliquerAsync(cn, tx, q, ct), ct));
            }));
    }

    /// <summary>
    /// Joue <paramref name="geste"/> dans UNE transaction : refuse, tout est annule ; fait, sa ligne va au journal des gestes de la base du
    /// greffe (famille « reglage », le code et sa table, avant et apres) DANS la transaction, puis elle est validee. L'instant
    /// <paramref name="maintenant"/> (date de l'historique d'une valeur) : l'heure du greffe (SED-015 CA05), jamais celle du serveur.
    /// </summary>
    private static async Task<IssueReference> JouerAsync(SqlConnection cn, Appelant moi, DateTime maintenant,
                                                         Func<SqlTransaction, DateTime, Task<IssueReference>> geste, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            var issue = await geste(tx, maintenant);
            if (!issue.Fait || issue.Liste is not { } l)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return issue;
            }
            await JournalGestes.EcrireAsync(cn, tx, moi, TenueReferences.Ecran, "reglage", $"le code {issue.Code} de {l.Table}", $"{l.Table}|{issue.Code}",
                                            issue.Verbe, issue.Avant, issue.Apres, ct);
            await tx.CommitAsync(ct);
            return issue;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static IResult Rendre(IssueReference issue)
    {
        var tenue = new ReferenceTenue(issue.Fait, issue.Message, issue.Valeur);
        return issue.Fait ? Results.Ok(tenue) : Results.Json(tenue, statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>403 si l'agent n'a pas la fonction GTABREF dans la base de ce greffe ; null s'il l'a.</summary>
    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, RoutesReferences.FonctionTenir, ct)).Autorise ? null
            : Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{RoutesReferences.FonctionTenir}'." },
                           statusCode: StatusCodes.Status403Forbidden);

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
