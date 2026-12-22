using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Reglages;

/// <summary>
/// LES REGLAGES DU GREFFE ET SES DATES DE TRAVAIL (plan « Reconstruction de RIG — phase 3 », lot 5 : TRA-017, TRA-020, TRA-025) : les
/// routes de <see cref="RoutesReglages"/>, pour un agent admis (PolitiquesSocle.AgentAdmis), posee une fois sur le groupe.
///
///   - Dates de travail ({greffe}) : lues dans la base V3 du greffe (CatalogueGreffes.OuvrirBaseV3Async), par tout agent admis ;
///     modifiees avec la fonction de RIG v2 du processus GESTDATE (ServiceDroits.VerifierAsync, 403 « Vous n'êtes pas autorisé a
///     executer le processus 'GESTDATE'. » comme FormRigClientAccueil.cs:1946), le geste au journal de la base du greffe dans sa
///     transaction (famille « reglage »). Un refus de RIG v2 : 422 avec son motif, rien d'ecrit.
///   - Reglages de traitement ({code}) : dans la ligne COMMUNE du greffe (soc.GreffeInfoV2, base commune), comme RIG v2 dans
///     COMMUN_RIG.dbo.GREFFE. Modifier exige le droit de modifier le greffe -- la regle de l'outil d'exploitation PROC_GREFFE qui les
///     saisit dans RIG v2 (OPE_EDITER_GREFFE.cs:30-38, ServiceDroits.PeutModifierLeGreffe), la meme que la date de passage ; le geste va
///     au journal de la base commune (famille « greffe »), dans sa transaction.
///   - Description ({greffe}) : lue dans la base V3 du greffe, par tout agent admis (RIG v2 n'a aucun ecran qui l'ecrive).
/// </summary>
internal sealed class ModuleReglages : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // ------------------------------------------------------------ TRA-017
        // Les dates de travail se lisent et se decident a l'heure du greffe (SED-015 CA05), pas a celle du serveur.
        groupe.MapGet(RoutesReglages.DatesTravail, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                    TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                var peut = (await droits.VerifierAsync(http, commune, moi, RoutesReglages.FonctionDatesTravail, ct)).Autorise;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                return Results.Ok(new DatesTravailGreffe(greffe, await DatesTravail.ListeAsync(cn, null, maintenant, ct), peut));
            }));

        groupe.MapPut(RoutesReglages.DateTravail, (string greffe, string date, SaisieDateTravail saisie, HttpContext http, CatalogueGreffes c,
                                                   ServiceDroits droits, BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (!(await droits.VerifierAsync(http, commune, moi, RoutesReglages.FonctionDatesTravail, ct)).Autorise)
                    return Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{RoutesReglages.FonctionDatesTravail}'." },
                                        statusCode: StatusCodes.Status403Forbidden);
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
                try
                {
                    var issue = await DatesTravail.ModifierAsync(cn, tx, date, saisie, maintenant, ct);
                    if (issue.Absente)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        return Results.NotFound(new { motif = issue.Message });
                    }
                    if (!issue.Fait)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        return Results.Json(new ResultatDateTravail(false, issue.Message, null, null), statusCode: StatusCodes.Status422UnprocessableEntity);
                    }
                    var (avant, apres) = (issue.Avant!, issue.Apres!);
                    await JournalGestes.EcrireAsync(cn, tx, moi, saisie.Ecran, ModuleGreffes.FamilleReglage, $"la date de travail {apres.Code}", apres.Code,
                        "a modifie", Trace(avant), Trace(apres), ct);
                    await tx.CommitAsync(ct);
                    return Results.Ok(new ResultatDateTravail(true, issue.Message, issue.Avertissement, apres));
                }
                catch
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw;
                }
            }));

        // ------------------------------------------------------------ TRA-020
        groupe.MapGet(RoutesReglages.Traitement, async (string code, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                       CancellationToken ct) =>
        {
            if (await c.LireAsync(code, ct) is null) return GreffeInconnu(code);
            if (await droits.AppelantAsync(http, commune, ct) is not { } moi) return Inconnu();
            await using var cn = await commune.OuvrirAsync(ct);
            return Results.Ok(ReglagesTraitement.Vue(code, await ReglagesTraitement.LireAsync(cn, code, ct), ServiceDroits.PeutModifierLeGreffe(moi)));
        });

        groupe.MapPut(RoutesReglages.ReglageTraitement, async (string code, string reglage, SaisieReglageTraitement saisie, HttpContext http,
                                                              CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct) =>
        {
            if (await c.LireAsync(code, ct) is null) return GreffeInconnu(code);
            if (await droits.AppelantAsync(http, commune, ct) is not { } moi) return Inconnu();
            if (!ServiceDroits.PeutModifierLeGreffe(moi))
                return Results.Json(new RefusGreffe($"Modification refusee : le compte {moi.CompteWindows} n'a pas le droit de modifier le greffe " +
                                                    $"(il faut etre {ServiceDroits.QuiPeutModifierLeGreffe})."),
                                    statusCode: StatusCodes.Status403Forbidden);
            var valeur = saisie.Valeur?.Trim();
            if (ReglagesTraitement.Refus(reglage, valeur) is { } refus)
                return Results.Json(new RefusGreffe(refus), statusCode: StatusCodes.Status400BadRequest);
            await using var cn = await commune.OuvrirAsync(ct);
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
            try
            {
                var texte = await ReglagesTraitement.TexteAsync(cn, tx, code, ct);
                var avant = ReglagesTraitement.Lire(texte);
                var nouveau = ReglagesTraitement.Poser(texte, reglage, valeur);
                if (nouveau == (texte ?? ""))
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return Results.Json(new RefusGreffe("Rien à enregistrer : le réglage a déjà cette valeur."), statusCode: StatusCodes.Status409Conflict);
                }
                await ReglagesTraitement.EcrireAsync(cn, tx, code, nouveau, ct);
                var cle = avant.Ecriture(reglage.Trim());
                await JournalGestes.EcrireAsync(cn, tx, moi, saisie.Ecran, ModuleGreffes.FamilleGreffe, $"le reglage de traitement {cle} du greffe {code}",
                    code, valeur is null ? "a supprime" : "a modifie",
                    new { reglage = cle, valeur = avant.Contient(cle) ? avant.Valeur(cle) : null },
                    new { reglage = cle, valeur }, ct);
                await tx.CommitAsync(ct);
                return Results.Ok(ReglagesTraitement.Vue(code, ReglagesTraitement.Lire(nouveau), true));
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw;
            }
        });

        // ------------------------------------------------------------ TRA-025
        groupe.MapGet(RoutesReglages.Description, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                   CancellationToken ct)
            => SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } _) return Inconnu();
                var nom = (await c.LireAsync(greffe, ct))?.Nom ?? greffe;
                return Results.Ok(await DescriptionDuGreffe.LireAsync(cn, greffe, nom, ct));
            }));
    }

    /// <summary>Ce que le journal garde d'une date de travail, avant et apres.</summary>
    private static object Trace(DateTravailGreffe d)
        => new { dateTravail = d.DateTravail, dateFraicheur = d.DateFraicheur, automatique = d.Automatique, fraicheurAutomatique = d.FraicheurAutomatique,
                 ancienneDateTravail = d.AncienneDateTravail };

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);

    private static IResult GreffeInconnu(string code)
        => Results.Json(new RefusGreffe($"Le greffe « {code} » n'est pas au catalogue commun."), statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, CancellationToken ct, Func<SqlConnection, Task<IResult>> travail)
    {
        SqlConnection cn;
        try { cn = await c.OuvrirBaseV3Async(greffe, ct); }
        catch (GreffeInconnu e) { return ReponseGreffeNonOuvert.Pour(e); }
        catch (BaseGreffeInjoignable e) { return ReponseGreffeNonOuvert.Pour(e); }
        await using (cn) return await travail(cn);
    }
}
