using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Ged;

/// <summary>
/// Les routes de la GED DU GREFFE (SED-009 a SED-011, lot 15 du plan-78e3a1ea) : sur la base V3 du greffe de l'adresse ouverte par le catalogue
/// commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis) et identifie dans la base du greffe. Lire un document ou la liste ne
/// demande rien de plus (comme les pieces d'un dossier, LecturePiecesDossier) ; chaque geste exige la fonction de RIG v2 de son ecran
/// (RoutesGed.Fonction*, ServiceDroits.VerifierAsync), s'ecrit dans UNE transaction et trace au journal des gestes (EcrivainsEcrans.JouerAsync).
/// </summary>
internal sealed class ModuleGed : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesGed.Documents, (string greffe, string? type, int? id, string? affaire, string? reference, int? source, string? numero,
                                            HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await GedGreffe.DocumentsAsync(cn, new GedGreffe.Criteres(type, id, affaire, reference, source, numero), RoutesGed.Plafond, ct));
            }));

        groupe.MapGet(RoutesGed.Fichier, (string greffe, string numero, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                          CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return await GedGreffe.FichierAsync(cn, numero, ct) is { } f
                    ? Results.Ok(f)
                    : Results.NotFound(new RefusGreffe($"Le document {numero} n'est pas dans la GED du greffe."));
            }));

        groupe.MapGet(RoutesGed.Decisions, (string greffe, string numero, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                            CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return await ClasseurJudiciaire.DecisionsAsync(cn, null, numero, ct) is { } d
                    ? Results.Ok(d)
                    : Results.NotFound(new RefusGreffe($"Le document {numero} n'est pas dans la GED du greffe."));
            }));

        groupe.MapGet(RoutesGed.Modeles, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await ClasseurJudiciaire.ModelesAsync(cn, ct));
            }));

        groupe.MapGet(RoutesGed.CopiesConformes, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is null) return Inconnu();
                return Results.Ok(await ClasseurJudiciaire.CopiesConformesAsync(cn, ct));
            }));

        groupe.MapGet(RoutesGed.Destinataires, (string greffe, string documents, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesGed.FonctionDiffuser, ct, RoutesGed.FonctionGedJudiciaire) is { } refus) return refus;
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                // Une lecture : la transaction n'est jamais validee.
                await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
                var lecture = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()), moi, maintenant, numeros);
                return Results.Ok(await ClasseurJudiciaire.DestinatairesAsync(lecture,
                    documents.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), ct));
            }));

        groupe.MapGet(RoutesGed.Controle, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, RoutesGed.FonctionControle, ct) is { } refus) return refus;
                return Results.Ok(await ControleStockage.DernierAsync(cn, ct));
            }));

        groupe.MapPost(RoutesGed.Deposer, (string greffe, DepotDocumentGed demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                           BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, RoutesGed.FonctionDeposer, TypeGeste.Creer, "Ranger un document reçu",
                     (g, jeton) => GedGreffe.DeposerAsync(g, demande, jeton), ct,
                     EntitesGed.Judiciaires.Contains(demande.TypeEntite) ? RoutesGed.FonctionGedJudiciaire : null));

        groupe.MapPost(RoutesGed.Lier, (string greffe, LiensDocumentGed demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                        BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, RoutesGed.FonctionLier, TypeGeste.Modifier, "Lier à une décision",
                     (g, jeton) => ClasseurJudiciaire.LierAsync(g, demande, jeton), ct, RoutesGed.FonctionGedJudiciaire));

        groupe.MapPost(RoutesGed.Diffuser, (string greffe, DiffusionGed demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                            BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, RoutesGed.FonctionDiffuser, TypeGeste.Creer, "Envoyer par e-mail",
                     (g, jeton) => ClasseurJudiciaire.DiffuserAsync(g, demande, jeton), ct, RoutesGed.FonctionGedJudiciaire));

        groupe.MapPost(RoutesGed.Controle, (string greffe, DemandeControleGed demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                            BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, RoutesGed.FonctionControle, TypeGeste.Agir,
                     demande.Reprendre ? "Reprendre de zéro" : "Poursuivre", (g, jeton) => ControleStockage.ControlerAsync(g, demande, jeton), ct));

        groupe.MapPost(RoutesGed.Reprise, (string greffe, DemandeRepriseGed demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                           BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, horloge, greffe, RoutesGed.FonctionControle, TypeGeste.Agir, "Reprendre la GED de RIG v2",
                     (g, jeton) => GedGreffe.ReprendreAsync(g, demande.Plafond, jeton), ct));
    }

    /// <summary>Un geste de la GED : l'agent, sa fonction, puis le geste dans sa transaction, a l'heure du greffe (SED-015 CA05) ; 200 fait,
    /// 422 refuse (rien d'ecrit), 403 sans droit, 409 pour un greffe sans fuseau.</summary>
    private static Task<IResult> Geste(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, DistributeurNumeros numeros,
                                       TimeProvider horloge, string greffe, string fonction, TypeGeste type, string nom,
                                       Func<GesteEnCours, CancellationToken, Task<IssueGeste>> jouer, CancellationToken ct, string? suffit = null)
        => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
            if (await NonAutorise(http, droits, commune, moi, fonction, ct, suffit) is { } refus) return refus;
            if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
            var geste = new GesteEcran(type, [], new Dictionary<string, string>()) { Nom = nom };
            var resultat = await EcrivainsEcrans.JouerAsync(GedGreffe.Ecran, nameof(GedGreffe), jouer, cn, geste, moi, maintenant, numeros, ct);
            return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
        });

    /// <summary>Le refus si l'agent n'a ni <paramref name="fonction"/> ni <paramref name="suffit"/>.</summary>
    /// <remarks>Aucun role de RIG_DEV n'accorde GEDJUD_EDITION, GED_LIER_DJ ni GEDMOD (184 comptes ont GEDJUD, lu le 24/12/2026) : exiges seuls, ils refusaient
    /// le geste a tous. RIG v2 ouvre les trois fenetres depuis la GED judiciaire sans verifier de droit (FORM_GED_EDITION.cs:17, OPE_RESULTAT_TREEVIEW.cs:921,
    /// OPE_RECHERCHE_DOC.cs:691) : le droit de cette GED suffit, comme pour EPENATTENTE (DroitsDesGestes.cs).</remarks>
    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, string fonction, CancellationToken ct,
                                                    string? suffit = null)
        => (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise
           || suffit is not null && (await droits.VerifierAsync(http, commune, moi, suffit, ct)).Autorise
            ? null
            : Results.Json(new RefusGreffe(DroitsDesGestes.NonAutorise(fonction)), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new RefusGreffe("Agent inconnu dans la base de ce greffe."), statusCode: StatusCodes.Status403Forbidden);
}
