using System.Security.Cryptography;
using System.Text;
using RigV3.Contrats.Jarvitel;

namespace RigV3.Serveur.Socle.Jarvitel;

/// <summary>
/// LA CLE DE SERVICE DU RELAIS JARVITEL (plan-9741df71, decision 3). Le relais pose a cote d'Autowin, et rig.mjs, n'ont pas de
/// session d'agent : ils s'annoncent par une cle, dans l'en-tete <see cref="RoutesBoiteJarvitel.EnTeteCle"/>. Le serveur la lit
/// dans sa configuration, comme ses autres reglages : <see cref="Reglage"/> (« Jarvitel__CleRelais » en variable
/// d'environnement du service, ou appsettings.json du serveur). Elle n'est jamais dans l'application, un message, un journal
/// ni un commit.
///
/// <see cref="Refus"/> juge une requete, AVANT toute autre regle :
///  - 503 tant que la configuration n'a pas de cle (ou une cle de moins de <see cref="LongueurMinimale"/> signes) : les routes
///    du relais sont FERMEES, jamais ouvertes faute de cle ;
///  - 401 sans l'en-tete, ou avec une autre cle ;
///  - null : admis.
/// La comparaison se fait sur les empreintes SHA-256 des deux cles, a temps constant (CryptographicOperations.FixedTimeEquals) :
/// ni le contenu ni la longueur de la cle ne se devinent au temps de reponse.
///
/// La configuration est relue a chaque requete : une cle changee dans appsettings.json vaut des le rechargement du fichier.
/// Utilise par ModuleJarvitel (la boite, lot 1) et les mains de Jarvitel (lot 4) : <see cref="ExigerCleRelaisJarvitel{T}"/>
/// sur un groupe de routes. Le filtre passe APRES la lecture des parametres : une route du relais qui recoit un corps le lit
/// elle-meme (HttpContext), apres le filtre, pour qu'aucun corps ne soit lu sans la cle.
/// </summary>
public sealed class CleRelaisJarvitel(IConfiguration configuration)
{
    /// <summary>Le reglage qui porte la cle.</summary>
    public const string Reglage = "Jarvitel:CleRelais";

    /// <summary>Une cle plus courte compte comme absente (routes fermees) : par exemple 32 octets tires au hasard, en base 64
    /// (44 signes).</summary>
    public const int LongueurMinimale = 32;

    /// <summary>Le serveur a une cle utilisable : les routes du relais sont ouvertes (a qui la presente).</summary>
    public bool Ouverte => CleConfiguree() is not null;

    /// <summary>Null si la requete presente la cle du serveur ; sinon la reponse a rendre (503 fermee, 401 refusee).</summary>
    public IResult? Refus(HttpContext http)
    {
        if (CleConfiguree() is not { } attendue)
            return Results.Json(new { erreur = "Les routes du relais Jarvitel sont fermees : le serveur n'a pas de cle de relais." },
                                statusCode: StatusCodes.Status503ServiceUnavailable);
        var presentees = http.Request.Headers[RoutesBoiteJarvitel.EnTeteCle];
        if (presentees.Count != 1 || !Egales(presentees[0] ?? string.Empty, attendue))
            return Results.Json(new { erreur = "Cle de relais absente ou refusee." }, statusCode: StatusCodes.Status401Unauthorized);
        return null;
    }

    private string? CleConfiguree()
        => configuration[Reglage]?.Trim() is { Length: >= LongueurMinimale } cle ? cle : null;

    /// <summary>Compare deux cles a temps constant, par leurs empreintes SHA-256 (meme longueur quelles que soient les cles).</summary>
    internal static bool Egales(string presentee, string attendue)
        => CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presentee)),
                                                   SHA256.HashData(Encoding.UTF8.GetBytes(attendue)));
}

public static class FiltreCleRelaisJarvitel
{
    /// <summary>Exige la cle du relais (<see cref="CleRelaisJarvitel.Refus"/>) sur ces routes : 503 / 401 avant la route.</summary>
    public static TBuilder ExigerCleRelaisJarvitel<TBuilder>(this TBuilder routes) where TBuilder : IEndpointConventionBuilder
        => routes.AddEndpointFilter(async (contexte, suite) =>
            contexte.HttpContext.RequestServices.GetRequiredService<CleRelaisJarvitel>().Refus(contexte.HttpContext) is { } refus
                ? refus
                : await suite(contexte));
}
