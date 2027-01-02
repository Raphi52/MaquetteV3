using System.Diagnostics;
using System.Text.Json;

namespace RigV3Desktop.Pont;

/// <summary>Une saisie tenue par le C#, rangee avec celles des pages (Pont/SaisiesServeur.cs). Qui s'en sert, et pourquoi : Pont/PlanTravailSaisies.cs.</summary>
internal static class SaisieTenue
{
    public const string Fiche = "AFFAIRE_FICHE", Courrier = "AFFAIRE_COURRIER", Mail = "AFFAIRE_MAIL", Tache = "AFFAIRE_TACHE", EnvoiPieces = "AFFAIRE_ENVOI_PIECES", Editions = "AFFAIRE_EDITIONS";

    // Un contenu d'une autre version de l'application, ou il manque une valeur, ne se lit pas a moitie.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>Depose l'etat de la saisie ; null : finie, videe ou abandonnee.</summary>
    public static void Garder<T>(string ecran, string contexte, T? etat, bool toutDeSuite = false) where T : class
        => SaisiesServeur.Deposer("", ecran, contexte, etat is null ? null : JsonSerializer.Serialize(etat, Json), toutDeSuite);

    /// <summary>Ce qui est garde, et de quand il date ; null : rien. <c>Etat</c> null : garde, mais cette version ne sait pas le lire.</summary>
    public static (T? Etat, DateTime Le)? Reprendre<T>(string ecran, string contexte) where T : class
    {
        if (SaisiesServeur.Prendre(ecran, contexte) is not { } gardee) return null;
        try { return (JsonSerializer.Deserialize<T>(gardee.Contenu, Json), gardee.Le); }
        catch (JsonException e)
        {
            Trace.WriteLine($"RigV3 SOC-030 : saisie gardée illisible ({ecran}, {e.GetType().Name}).");
            return (null, gardee.Le);
        }
    }

    /// <summary>« du 22/12 à 14 h 05 », comme la page (web/src/brouillons.tsx).</summary>
    public static string Du(DateTime le) => $"du {le:dd}/{le:MM} à {le.Hour} h {le:mm}";

    public static string Illisible(DateTime le) => $"Votre saisie {Du(le)} n’a pas pu être relue.";
}
