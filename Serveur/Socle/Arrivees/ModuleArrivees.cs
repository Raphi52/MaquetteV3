using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Arrivees;

/// <summary>
/// LE COURRIER ARRIVÉ (plan « Reconstruction de RIG — phase 3 », lot 6 : TRA-004, TRA-005) : les routes de <see cref="RoutesArrivees"/>, dans
/// la base V3 du greffe de l'adresse (CatalogueGreffes.OuvrirBaseV3Async, par ModuleEcransMain.SurLaBase), pour un agent admis
/// (PolitiquesSocle.AgentAdmis) identifié dans CETTE base et porteur de la fonction de RIG v2 ARRIVEE (« Saisie des arrivées » ;
/// ServiceDroits.VerifierAsync ; « Vous n'êtes pas autorisé à exécuter le processus 'ARRIVEE'. », FormRigClientAccueil.cs:1946). Un geste
/// écrit va au journal des gestes dans sa transaction (EcrivainsEcrans.JouerAsync) ; un refus de RIG v2 = 422 avec son motif, rien d'écrit.
/// </summary>
internal sealed class ModuleArrivees : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        groupe.MapGet(RoutesArrivees.Choix, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                return Results.Ok(await ChoixPliAsync(cn, ct));
            }));

        groupe.MapPost(RoutesArrivees.Plis, (string greffe, PliArrivee pli, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                             DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                // Le pli arrive a l'heure du greffe (SED-015 CA05), pas a celle du serveur qui peut servir un autre fuseau.
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()) { Nom = "Enregistrer un pli" };
                var resultat = await EcrivainsEcrans.JouerAsync(PlisArrivee.Ecran, nameof(PlisArrivee),
                    (g, jeton) => PlisArrivee.JouerAsync(g, pli, jeton), cn, geste, moi, maintenant, numeros, ct);
                return Rendre(resultat);
            }));

        groupe.MapPost(RoutesArrivees.Registre, (string greffe, RechercheArrivees recherche, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                 BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
            => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
            {
                if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi) return Inconnu();
                if (await NonAutorise(http, droits, commune, moi, ct) is { } refus) return refus;
                var r = recherche with { Plafond = Math.Clamp(recherche.Plafond, 1, RoutesEcransMain.Plafond) };
                // La recherche de l'écran, lue avant le geste (lecture seule) : le registre montre ce que la liste montre.
                var lues = await LectureArrivees.LireAsync(cn, r, ct);
                if (lues.Lignes.Length == 0) return Rendre(new ResultatGeste(false, RegistreArrivees.AucuneArrivee));
                if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                var geste = new GesteEcran(TypeGeste.Modifier, [], new Dictionary<string, string>()) { Nom = "Éditer le registre des arrivées" };
                var resultat = await EcrivainsEcrans.JouerAsync(PlisArrivee.Ecran, nameof(RegistreArrivees),
                    (g, jeton) => RegistreArrivees.JouerAsync(g, greffe, r, lues, jeton), cn, geste, moi, maintenant, numeros, ct);
                return Rendre(resultat);
            }));
    }

    /// <summary>
    /// Ce que la saisie d'un pli propose : les types de demande saisis à l'arrivée (ULT_COMBO_CATEGORIE : CTGR_SAISIE_ARRIVEE = 1 et un abrégé ;
    /// leur nom, CTGR_NOM ; la case « Numérisation » ouverte ou non) et les agents actifs qu'on peut désigner (ULT_COMBO_UTILISATEUR). Lecture seule.
    /// </summary>
    private static async Task<ChoixPli> ChoixPliAsync(Microsoft.Data.SqlClient.SqlConnection cn, CancellationToken ct)
    {
        var types = new List<TypeDemandePli>();
        var numerises = string.Join(", ", PlisArrivee.TypesNumerises.Select(t => $"'{t}'"));
        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT t.Reference, MIN(ISNULL(t.Nom, t.LibelleEcran)) AS Nom,
                   MAX(CASE WHEN t.Reference IN ({numerises}) OR a.Reference IN ({numerises}) THEN 1 ELSE 0 END) AS Numerisation
            FROM rec.TypeDemande AS t LEFT JOIN rec.TypeDemande AS a ON a.Id = t.IdActivite
            WHERE {PlisArrivee.OffertALArrivee}
            GROUP BY t.Reference ORDER BY MIN(ISNULL(t.Nom, t.LibelleEcran))
            """, ct))
            while (await r.ReadAsync(ct))
                types.Add(new TypeDemandePli(FormeLigne.Texte(r, "Reference").Trim(), FormeLigne.Texte(r, "Nom").Trim(), Convert.ToInt32(r["Numerisation"]) == 1));
        var agents = new List<AgentDesignable>();
        await using (var r = await LectureV2.LireAsync(cn, """
            SELECT IdV2, LTRIM(RTRIM(CONCAT(Nom, ' ', Prenom))) AS Nom FROM soc.Compte WHERE IdV2 IS NOT NULL AND Desactive = 0 ORDER BY Nom, Prenom
            """, ct))
            while (await r.ReadAsync(ct)) agents.Add(new AgentDesignable(Convert.ToInt32(r["IdV2"]), FormeLigne.Texte(r, "Nom")));
        return new ChoixPli([.. types], [.. agents]);
    }

    private static IResult Rendre(ResultatGeste resultat)
        => resultat.Fait ? Results.Ok(resultat) : Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult?> NonAutorise(HttpContext http, ServiceDroits droits, BaseRig commune, Appelant moi, CancellationToken ct)
        => (await droits.VerifierAsync(http, commune, moi, RoutesArrivees.Fonction, ct)).Autorise
            ? null
            : Results.Json(new { motif = $"Vous n'êtes pas autorisé à exécuter le processus '{RoutesArrivees.Fonction}'." },
                           statusCode: StatusCodes.Status403Forbidden);

    private static IResult Inconnu()
        => Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
}
