using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>
/// LE TRAITEMENT D'UNE DEMANDE (plan « Reconstruction de RIG — phase 3 », lot 2 : TRA-001, TRA-002, TRA-021) : les routes de
/// <see cref="RoutesSocleDemandes"/>, dans la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async), pour un agent admis
/// (PolitiquesSocle.AgentAdmis) identifie dans CETTE base. Chaque route exige la fonction de RIG v2 du geste (ServiceDroits.VerifierAsync) :
/// MDEMANDE pour corriger, RAP_DEM pour le rapport, CTRLACT pour l'activite, le traitement de la demande pour l'interrompre ou la
/// reprendre (« Vous n'etes pas autorise a executer le processus 'X'. », FormRigClientAccueil.cs:1946). La fiche se lit sans fonction
/// (comme la liste des demandes) et dit si l'agent peut la corriger. Un geste ecrit va au journal des gestes dans sa transaction ; un
/// refus de RIG v2 = 422 avec son motif, rien d'ecrit.
/// </summary>
internal sealed class ModuleDemandes : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapPost(RoutesSocleDemandes.Fiche, (string greffe, DemandeVisee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                   BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await LectureDemande.LireAsync(cn, null, q.Numero ?? "", verrou: false, ct) is not { } d) return Absente(q.Numero);
                var peut = (await droits.VerifierAsync(http, commune, moi, Fonction(q.Correction), ct)).Autorise;
                return Results.Ok(await LectureDemande.FicheAsync(cn, null, d, peut, q.Correction, ct));
            }));

        groupe.MapPost(RoutesSocleDemandes.Liasses, (string greffe, DemandeVisee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                     BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, Fonction(q.Correction), ct) is { } refus) return refus;
                if (await LectureDemande.LireAsync(cn, null, q.Numero ?? "", verrou: false, ct) is not { } d) return Absente(q.Numero);
                return Results.Ok(await LiasseDemandeV2.LireAsync(cn, d.Id, ct));
            }));

        groupe.MapPost(RoutesSocleDemandes.Historique, (string greffe, DemandeVisee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                        BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesSocleDemandes.FonctionRapport, ct) is { } refus) return refus;
                if (await LectureDemande.LireAsync(cn, null, q.Numero ?? "", verrou: false, ct) is not { } d) return Absente(q.Numero);
                return Results.Ok(await LectureDemande.HistoriqueAsync(cn, d, ct));
            }));

        groupe.MapPost(RoutesSocleDemandes.Activite, (string greffe, RechercheActivite q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesSocleDemandes.FonctionActivite, ct) is { } refus) return refus;
                return Results.Ok(await LectureDemande.ActiviteAsync(cn, q, ct));
            }));

        groupe.MapPost(RoutesSocleDemandes.Corriger, (string greffe, CorrectionDemande q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, TimeProvider horloge, DistributeurNumeros numeros, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                var correction = q.Correction is not null;
                if (await NonAutorise(http, droits, commune, moi, Fonction(correction), ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } heure) return HorlogeGreffe.SansHeure(greffe);
                var issue = await JouerAsync(cn, moi, heure, (tx, maintenant) => GestesDemande.CorrigerAsync(
                    new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), moi, maintenant, numeros), q, ct), ct);
                return await Rendre(cn, http, droits, commune, moi, issue, ct, correction);
            }));

        groupe.MapPost(RoutesSocleDemandes.Interrompre, (string greffe, InterruptionDemande q, HttpContext http, CatalogueGreffes c,
                                                         ServiceDroits droits, BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await LectureDemande.LireAsync(cn, null, q.Numero ?? "", verrou: false, ct) is not { } d) return Absente(q.Numero);
                if (await NonAutorise(http, droits, commune, moi, d.Processus, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } heure) return HorlogeGreffe.SansHeure(greffe);
                var issue = await JouerAsync(cn, moi, heure, (tx, maintenant) => GestesDemande.InterrompreAsync(cn, tx, moi, maintenant, q, ct), ct);
                return await Rendre(cn, http, droits, commune, moi, issue, ct);
            }));

        groupe.MapPost(RoutesSocleDemandes.Reprendre, (string greffe, DemandeVisee q, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await LectureDemande.LireAsync(cn, null, q.Numero ?? "", verrou: false, ct) is not { } d) return Absente(q.Numero);
                // Une demande arrivee se qualifie par « Modifier une demande » (_ReprendreProcessus : PROC_MDEMANDE).
                var fonction = d.Etat == "A" ? RoutesSocleDemandes.FonctionModifier : d.Processus;
                if (await NonAutorise(http, droits, commune, moi, fonction, ct) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } heure) return HorlogeGreffe.SansHeure(greffe);
                var issue = await JouerAsync(cn, moi, heure, (tx, maintenant) => GestesDemande.ReprendreAsync(cn, tx, moi, maintenant, q.Numero ?? "", ct), ct);
                var reprise = issue.Reprise ?? new RepriseDemande(issue.Fait, issue.Message);
                return issue.Fait ? Results.Ok(reprise) : Results.Json(reprise, statusCode: StatusCodes.Status422UnprocessableEntity);
            }));
    }

    /// <summary>
    /// Joue <paramref name="geste"/> dans UNE transaction : refuse, tout est annule ; ecrit, sa ligne va au journal des gestes de la base du
    /// greffe (famille « demande », avant et apres) DANS la transaction, puis elle est validee. L'instant <paramref name="maintenant"/> : l'heure
    /// du greffe (SED-015 CA05), jamais celle du serveur.
    /// </summary>
    private static async Task<IssueDemande> JouerAsync(SqlConnection cn, Appelant moi, DateTime maintenant,
                                                       Func<SqlTransaction, DateTime, Task<IssueDemande>> geste, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            var issue = await geste(tx, maintenant);
            if (!issue.Fait || issue.Demande is not { } d)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return issue;
            }
            await JournalGestes.EcrireAsync(cn, tx, moi, GestesDemande.Ecran, "demande", $"la demande {d.Numero}", d.Id.ToString(),
                                            "a modifie", issue.Avant, issue.Apres, ct);
            await tx.CommitAsync(ct);
            return issue;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>La fonction de RIG v2 du geste : XDEMANDE pour « Corriger », MDEMANDE pour « Modifier ».</summary>
    private static string Fonction(bool correction) => correction ? RoutesSocleDemandes.FonctionCorriger : RoutesSocleDemandes.FonctionModifier;

    /// <summary>Le resultat d'une correction ou d'une interruption, avec la fiche relue apres le geste (ou telle qu'elle est apres un refus).</summary>
    private static async Task<IResult> Rendre(SqlConnection cn, HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi,
                                              IssueDemande issue, CancellationToken ct, bool correction = false)
    {
        FicheDemande? fiche = null;
        if (issue.Demande is { } d && await LectureDemande.LireAsync(cn, null, d.Numero, verrou: false, ct) is { } relue)
            fiche = await LectureDemande.FicheAsync(cn, null, relue,
                (await droits.VerifierAsync(http, commune, moi, Fonction(correction), ct)).Autorise, correction, ct);
        var resultat = new ResultatDemande(issue.Fait, issue.Message) { Fiche = fiche, Avertissement = issue.Avertissement };
        return issue.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>403 si l'agent n'a pas la fonction <paramref name="fonction"/> dans la base de ce greffe ; null s'il l'a.</summary>
    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, string fonction,
                                                    CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(fonction) && (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise) return null;
        return Results.Json(new { motif = string.IsNullOrWhiteSpace(fonction)
                                      ? "Cette demande ne peut pas être traitée : elle n'a pas de traitement."
                                      : $"Vous n'êtes pas autorisé à exécuter le processus '{fonction}'." },
                            statusCode: StatusCodes.Status403Forbidden);
    }

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);

    private static IResult Absente(string? numero)
        => Results.NotFound(new { motif = $"Demande introuvable dans la base du greffe ({numero?.Trim()})." });

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await travail(cn);
    }
}
