using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;
using RigV3.Serveur.Socle.Reglages;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// Les routes de L'IMPRESSION d'un greffe (SED-004 a SED-007 ; lot 13 du plan-78e3a1ea) : sur la base V3 du greffe de l'adresse ouverte par le
/// catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis), identifie dans la base du greffe et porteur de la fonction de
/// RIG v2 de la partie appelee (RoutesImpression : EDT_DIFF pour les files, RELANCELOT pour les lots, IMP_WIN pour les imprimantes,
/// PROC_PAPERCUT pour les impressions retenues ; ServiceDroits.VerifierAsync). Chaque geste s'ecrit dans UNE transaction et trace au journal
/// des gestes (EcrivainsEcrans.JouerAsync) ; les listes sont des lectures. L'imprimante physique est un service (<see cref="IImprimantePhysique"/>) :
/// l'imprimante simulee (ImprimanteFichier), sauf reglage « Impression:Mode » = « Windows » (ImprimanteWindows).
/// </summary>
internal sealed class ModuleImpression : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(Choisir(configuration));

    /// <summary>L'imprimante du serveur d'apres ses reglages : simulee, sauf « Impression:Mode » = « Windows ».</summary>
    private static IImprimantePhysique Choisir(IConfiguration configuration)
    {
        var dossier = configuration[ImprimanteFichier.CleDossier] ?? "";
        return OperatingSystem.IsWindows() && string.Equals(configuration[ImprimanteWindows.CleMode]?.Trim(), ImprimanteWindows.ModeWindows, StringComparison.OrdinalIgnoreCase)
            ? new ImprimanteWindows(dossier) : new ImprimanteFichier(dossier);
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // ---- SED-004 : les files differees.
        groupe.MapGet(RoutesImpression.Files, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => Lecture(http, c, droits, commune, greffe, RoutesImpression.FonctionFiles, ct,
                       async (cn, _) => Results.Ok(await FilesDifferees.LireAsync(cn, RoutesEditionsSuivi.Plafond, ct))));

        groupe.MapPost(RoutesImpression.MettreEnFile, (string greffe, MiseEnFile demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionFiles, TypeGeste.Agir, FilesDifferees.GesteMettre,
                     (g, _, jeton) => FilesDifferees.MettreEnFileAsync(g, demande, jeton), ct));

        groupe.MapPost(RoutesImpression.ImprimerFile, (string greffe, ImpressionFile demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                       BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionFiles, TypeGeste.Agir, FilesDifferees.GesteImprimer,
                     (g, contexte, jeton) => FilesDifferees.ImprimerAsync(g, greffe, demande, contexte, jeton), ct));

        // ---- SED-005 : les lots et leurs groupes.
        groupe.MapGet(RoutesImpression.Lots, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => Lecture(http, c, droits, commune, greffe, RoutesImpression.FonctionLots, ct,
                       async (cn, _) => Results.Ok(await LotsEtGroupes.LireAsync(cn, greffe, ct))));

        groupe.MapPost(RoutesImpression.Relancer, (string greffe, RelanceLot demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                   BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionLots, TypeGeste.Agir,
                     demande.ToutReimprimer ? LotsEtGroupes.GesteToutReimprimer : LotsEtGroupes.GesteImprimer,
                     (g, contexte, jeton) => LotsEtGroupes.RelancerAsync(g, greffe, demande, contexte, jeton), ct));

        // ---- SED-006 : les imprimantes du greffe.
        groupe.MapGet(RoutesImpression.Imprimantes, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => Lecture(http, c, droits, commune, greffe, RoutesImpression.FonctionImprimantes, ct,
                       async (cn, _) => Results.Ok(await DeclarationsImprimantes.LireAsync(cn, ct))));

        groupe.MapPost(RoutesImpression.Imprimantes, (string greffe, RedirectionImprimante demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                      BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionImprimantes, TypeGeste.Enregistrer, "Déclarer une imprimante",
                     (g, _, jeton) => DeclarationsImprimantes.DeclarerAsync(g, demande, jeton), ct));

        groupe.MapPost(RoutesImpression.SupprimerImprimante, (string greffe, NomImprimante demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                              BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionImprimantes, TypeGeste.Supprimer, "Supprimer une imprimante",
                     (g, _, jeton) => DeclarationsImprimantes.SupprimerAsync(g, demande, jeton), ct));

        // ---- SED-007 : les impressions retenues (PaperCut).
        groupe.MapGet(RoutesImpression.EnAttente, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => Lecture(http, c, droits, commune, greffe, RoutesImpression.FonctionAttente, ct,
                       async (cn, moi) => Results.Ok(await RetenuesPaperCut.LireAsync(cn, moi.CompteWindows, await PaperCutActifAsync(commune, greffe, ct),
                                                                                       moi.EstAmitel, ct))));

        groupe.MapPost(RoutesImpression.Liberer, (string greffe, LiberationImpressions demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                  BaseRig commune, DistributeurNumeros numeros, IImprimantePhysique imprimante, TimeProvider horloge, CancellationToken ct)
            => Geste(http, c, droits, commune, numeros, imprimante, horloge, greffe, RoutesImpression.FonctionAttente, TypeGeste.Agir, "Libérer mes impressions",
                     (g, contexte, jeton) => RetenuesPaperCut.LibererAsync(g, greffe, demande, contexte, jeton), ct));
    }

    /// <summary>PaperCut actif pour le greffe (reglage PAPERCUT_ACTIF de la base commune, ReglagesTraitement.PaperCut ; lot 5).</summary>
    internal static async Task<bool> PaperCutActifAsync(BaseRig commune, string greffe, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        return (await ReglagesTraitement.LireAsync(cn, greffe, ct)).Actif(ReglagesTraitement.PaperCut);
    }

    /// <summary>Une lecture : l'agent, son droit, puis la liste.</summary>
    private static Task<IResult> Lecture(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, string greffe, string fonction,
                                         CancellationToken ct, Func<Microsoft.Data.SqlClient.SqlConnection, Appelant, Task<IResult>> lire)
        => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
            if (await NonAutorise(http, droits, commune, moi, fonction, ct) is { } refus) return refus;
            return await lire(cn, moi);
        });

    /// <summary>Un geste : l'agent, son droit, PaperCut lu avant la transaction, puis le geste a l'heure du greffe (SED-015 CA05) ; 200 fait,
    /// 422 refuse (rien d'ecrit), 403 sans droit, 409 pour un greffe sans fuseau.</summary>
    private static Task<IResult> Geste(HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, DistributeurNumeros numeros,
                                       IImprimantePhysique imprimante, TimeProvider horloge, string greffe, string fonction, TypeGeste type, string nom,
                                       Func<GesteEnCours, ImprimeurGroupes.Contexte, CancellationToken, Task<IssueGeste>> jouer, CancellationToken ct)
        => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
            if (await NonAutorise(http, droits, commune, moi, fonction, ct) is { } refus) return refus;
            if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
            var contexte = new ImprimeurGroupes.Contexte(imprimante, await PaperCutActifAsync(commune, greffe, ct));
            var geste = new GesteEcran(type, [], new Dictionary<string, string>()) { Nom = nom };
            var resultat = await EcrivainsEcrans.JouerAsync(MessagesImpression.Ecran, nameof(ModuleImpression), (g, jeton) => jouer(g, contexte, jeton), cn, geste, moi,
                                                            maintenant, numeros, ct);
            return resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
        });

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, string fonction, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, fonction, ct)).Autorise
            ? null
            : Results.Json(new RefusGreffe(EditionsEtatsV2.NonAutorise(fonction)), statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new RefusGreffe("Agent inconnu dans la base de ce greffe."), statusCode: StatusCodes.Status403Forbidden);
}
