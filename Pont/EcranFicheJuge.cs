using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>La fiche d'un juge pour l'écran « Acteurs », d'où elle vient et le motif d'une panne ; <paramref name="Fiche"/> null sans serveur ou en panne.</summary>
public sealed record VueFicheJuge(string Mode, string? Message, FicheJugeLue? Fiche);

/// <summary>
/// L'entrée de la fiche d'un juge (web/src/ecrans/FicheJuge.tsx, dans l'écran « Acteurs ») : la lire, créer, enregistrer et supprimer un juge par le serveur
/// (Serveur/Socle/EcransMain/FichesJuge.cs, les règles de GJUGE dans RIG v2). Sans serveur, rien n'est écrit. Lot 25 du plan-9ec7f16d, 24/12/2026.
/// </summary>
public static class EcranFicheJuge
{
    /// <summary>La fiche du juge <paramref name="id"/> ; 0 : une fiche vierge.</summary>
    [JSInvokable("FicheJuge.Lire")]
    public static Task<VueFicheJuge> Lire(int id) => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id);

    public static async Task<VueFicheJuge> LireAsync(ClientServeur? serveur, string? greffe, int id)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "la fiche du juge", (s, g) => s.LireAsync<FicheJugeLue>(
            RoutesEcransMain.Pour(RoutesFicheJuge.Fiche, g).Replace("{id}", id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)));
        return new VueFicheJuge(lu.Mode, lu.Message, lu.Valeur);
    }

    /// <summary>« Enregistrer » : le juge <paramref name="id"/> (0 : le créer) avec les seuls champs changés, par leur titre.</summary>
    [JSInvokable("FicheJuge.Enregistrer")]
    public static Task<ResultatGeste> Enregistrer(int id, Dictionary<string, string> champs)
        => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id == 0 ? TypeGeste.Creer : TypeGeste.Modifier, id, champs);

    /// <summary>« Supprimer » le juge <paramref name="id"/>.</summary>
    [JSInvokable("FicheJuge.Supprimer")]
    public static Task<ResultatGeste> Supprimer(int id) => GesteAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, TypeGeste.Supprimer, id, []);

    public static async Task<ResultatGeste> GesteAsync(ClientServeur? serveur, string? greffe, TypeGeste type, int id, Dictionary<string, string> champs)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesFicheJuge.Gestes, greffe),
            new GesteEcran(type, id == 0 ? [] : [id.ToString(System.Globalization.CultureInfo.InvariantCulture)], champs));
    }
}
