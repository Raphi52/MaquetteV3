using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Accueil;

/// <summary>
/// L'ACCUEIL DE L'AGENT (lot 3 du plan-78e3a1ea, 18/12/2026) : les chiffres clés du greffe (TRA-003, ChiffresDuGreffe.cs), les alertes
/// adressées à l'agent (TRA-018, AlertesDesAgents.cs), ce que le menu lui ouvre (TRA-019) ; et le calcul de fond des comptes de chaque
/// greffe (EXP-013, CalculAlertesGreffes.cs), servis par la route existante RoutesAlertes.Alertes.
/// Toutes les routes lisent la base V3 du greffe de l'adresse (404 greffe inconnu, 503 base muette, sans repli), au nom de l'agent de la
/// session (401 sans elle ; 403 s'il n'est pas un compte de ce greffe). RIG v2 ne demande aucun droit pour son accueil : la V3 non plus.
/// </summary>
internal sealed class ModuleAccueil : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<CalculAlertesGreffes>();
        services.AddHostedService(sp => sp.GetRequiredService<CalculAlertesGreffes>());
    }

    public void Brancher(IEndpointRouteBuilder routes)
    {
        var groupe = routes.MapGroup(string.Empty).RequireAuthorization(PolitiquesSocle.AgentAdmis);

        // Les chiffres du jour, les alertes et leur lecture se lisent et se datent a l'heure du greffe (SED-015 CA05), pas a celle du serveur.
        groupe.MapGet(RoutesAccueil.Chiffres, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                               TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, http, droits, commune, horloge, ct,
                         async (cn, moi, maintenant) => Results.Ok(await ChiffresDuGreffe.LireAsync(cn, moi.Id, maintenant, ct))));

        groupe.MapGet(RoutesAccueil.Alertes, (string greffe, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                              TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, http, droits, commune, horloge, ct,
                         async (cn, moi, maintenant) => Results.Ok(await AlertesDesAgents.LireAsync(cn, moi.Id, maintenant, ct))));

        groupe.MapPost(RoutesAccueil.Lue, (string greffe, int id, MarqueAlerte marque, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                           BaseRig commune, TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, http, droits, commune, horloge, ct, async (cn, moi, maintenant) =>
                Reponse(await AlertesDesAgents.MarquerAsync(cn, moi, id, marque.Lue, maintenant, ct), id, greffe)));

        groupe.MapPost(RoutesAccueil.Acquitter, (string greffe, int id, HttpContext http, CatalogueGreffes c, ServiceDroits droits, BaseRig commune,
                                                 TimeProvider horloge, CancellationToken ct)
            => SurLaBase(c, greffe, http, droits, commune, horloge, ct, async (cn, moi, maintenant) =>
                Reponse(await AlertesDesAgents.AcquitterAsync(cn, moi, id, maintenant, ct), id, greffe)));

        groupe.MapPost(RoutesAccueil.Menu, (string greffe, FonctionsDuMenu demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                            BaseRig commune, CancellationToken ct)
            => SurLaBase(c, greffe, http, droits, commune, ct, async (cn, moi) => Results.Ok(await DroitsDuMenuAsync(cn, moi.Id, demande.Codes, ct))));
    }

    private static IResult Reponse(AlerteAgent? alerte, int id, string greffe)
        => alerte is null ? Results.NotFound(new { motif = $"Aucune alerte {id} ne vous est adressée dans le greffe {greffe}." }) : Results.Ok(alerte);

    /// <summary>
    /// TRA-019 : ce que le menu ouvre à l'agent. RIG v2 montre au menu une fonction que l'agent n'a pas (PROCF_VISIBLE_SI_INTERDIT : 589 des
    /// 607 fonctions de son menu sur RIG_DEV, lu le 18/12/2026), grisée, et refuse de l'ouvrir : « Vous n'êtes pas autorisé à exécuter le
    /// processus 'X'. » (PROC_ACCUEIL\FORM_ACCUEIL.cs:1634-1650 ; ProcessusEtFonctionalite.isEnable, RigMetier\Habilitation\
    /// ProcessusEtFonctionalite.cs:73-81 : Utilisateur.ALaFonctionnalite). Le droit est celui de SOC-002 (ServiceDroits.FonctionsAutoriseesAsync,
    /// soc.Droit) ; un code qui n'est pas une fonction de RIG v2 est un écran de la V3 : ouvert à tous.
    /// </summary>
    internal static async Task<DroitsDuMenu> DroitsDuMenuAsync(SqlConnection cn, int idCompte, string[] codes, CancellationToken ct)
    {
        var autorisees = await ServiceDroits.FonctionsAutoriseesAsync(cn, idCompte, ct);
        var connues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT Code FROM soc.Fonction;", cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) connues.Add(r.GetString(0).Trim());
        return new DroitsDuMenu([.. codes.Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(code => new FonctionMenu(code, connues.Contains(code), !connues.Contains(code) || autorisees.Contains(code)))]);
    }

    /// <summary>La base du greffe et l'agent de la session dans ce greffe.</summary>
    private static async Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, HttpContext http, ServiceDroits droits, BaseRig commune,
                                                 CancellationToken ct, Func<SqlConnection, Appelant, Task<IResult>> faire)
        => await ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
        {
            var moi = await droits.AppelantAsync(http, commune, cn, ct);
            return moi is null
                ? Results.Json(new { motif = $"Votre compte n'est pas un agent du greffe {greffe}." }, statusCode: StatusCodes.Status403Forbidden)
                : await faire(cn, moi);
        });

    /// <summary>La meme chose, avec l'heure du greffe (SED-015 CA05) ; 409 pour un greffe sans fuseau.</summary>
    private static Task<IResult> SurLaBase(CatalogueGreffes c, string greffe, HttpContext http, ServiceDroits droits, BaseRig commune,
                                           TimeProvider horloge, CancellationToken ct, Func<SqlConnection, Appelant, DateTime, Task<IResult>> faire)
        => SurLaBase(c, greffe, http, droits, commune, ct, async (cn, moi)
            => await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is { } maintenant ? await faire(cn, moi, maintenant) : HorlogeGreffe.SansHeure(greffe));
}
