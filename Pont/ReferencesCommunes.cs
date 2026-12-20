using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// LES LISTES DE REFERENCE A L'ECRAN (lot 4 du plan « Reconstruction de RIG — phase 3 », 18/12/2026 : TRA-022, TRA-023). Le composant
/// unique de saisie d'une adresse et d'une identite (web/src/composants/SaisieAdresse.tsx) lit ici la liste postale d'un code postal,
/// les listes d'etat civil et le controle de ce qu'il saisit, dans le greffe de la session (Serveur/Socle/References/ModuleReferences.cs).
/// Sans serveur (la demonstration) ou sans greffe : aucune liste, le motif le dit, la saisie reste libre.
/// Mode d'emploi : docs/reconstruction/transverse-references.md.
/// </summary>
public static class ReferencesCommunes
{
    public const string SansServeur = "RIG n'est pas branché sur le serveur d'un greffe : la liste postale n'est pas disponible.";

    public const string SansGreffe = "Aucun greffe n'est ouvert dans cette session : la liste postale n'est pas disponible.";

    [JSInvokable("References.Communes")]
    public static Task<CommunesTrouvees> Communes(string? codePostal, string? pays, bool ressortSeulement)
        => AppelerAsync(RoutesReferences.Communes, new CommunesDemandees(codePostal, pays, ressortSeulement),
                        motif => new CommunesTrouvees([], motif));

    [JSInvokable("References.Liste")]
    public static Task<ListeReference> Liste(string liste, string? texte)
        => AppelerAsync(RoutesReferences.Liste, new ListeDemandee(liste, texte), motif => new ListeReference(liste, "", [], motif));

    [JSInvokable("References.Controler")]
    public static Task<AdresseControlee> Controler(AdresseSaisie? adresse, IdentiteSaisie? identite, bool ressortSeulement)
        => AppelerAsync(RoutesReferences.Controler, new SaisieAdresseIdentite(adresse, identite, ressortSeulement),
                        motif => new AdresseControlee(false, [new ErreurSaisieReference("", motif)], null, [], null));

    /// <summary>La reponse de <paramref name="route"/> dans le greffe de la session ; sinon <paramref name="refus"/> avec le motif.</summary>
    private static async Task<TReponse> AppelerAsync<TDemande, TReponse>(string route, TDemande demande, Func<string, TReponse> refus)
    {
        var (serveur, greffe) = (ClientServeur.Actif, SessionAgent.CodeGreffe);
        if (serveur is null) return refus(SansServeur);
        if (string.IsNullOrWhiteSpace(greffe)) return refus(SansGreffe);
        try
        {
            return await serveur.EnvoyerAsync<TDemande, TReponse>(RoutesReferences.Pour(route, greffe), demande);
        }
        catch (ErreurServeur e)
        {
            return refus(Motif(e.Corps) ?? e.CodeHttp switch
            {
                401 or 403 => $"Vous n'avez pas accès aux données du greffe {greffe}.",
                404 => "Le serveur de RIG ne connaît pas encore les listes de référence : il date d'avant cette fonction, il faut le relancer.",
                _ => $"Le serveur de RIG n'a pas rendu la liste ({e.CodeHttp}).",
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return refus($"Le serveur de RIG ne répond pas ({serveur.Adresse}, {e.GetType().Name}).");
        }
    }

    /// <summary>Le motif d'un refus du serveur (« motif » de RefusGreffe, ou d'un 403 des routes du socle) ; null s'il n'y en a pas.</summary>
    private static string? Motif(string? corps)
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try
        {
            using var doc = JsonDocument.Parse(corps);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("motif", out var m) ? m.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
