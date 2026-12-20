using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Le classeur d'une liste exportee : son nom et ses octets en base64, que l'ecran enregistre sur le poste ; sans contenu,
/// <see cref="Motif"/> dit pourquoi rien n'est exporte.</summary>
public sealed record ClasseurListe(string? Fichier, string? Contenu, string? Motif);

/// <summary>
/// TRA-026 : EXPORTER UNE LISTE VERS UN TABLEUR (lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026). Le bouton
/// « Exporter » de la barre d'une liste (web/src/composants/BarreListe.tsx) envoie les colonnes et les lignes qu'il montre ; le serveur
/// les met en classeur .xlsx (Serveur/Socle/Exports/ModuleExports.cs, RoutesExports.Classeur) dans le greffe de la session.
/// Sans serveur (la demonstration) ou sans greffe, aucun classeur : le motif le dit.
/// Mode d'emploi : docs/reconstruction/transverse-exports.md.
/// </summary>
public static class ExportListe
{
    public const string SansServeur = "RIG n'est pas branché sur le serveur d'un greffe : la liste ne s'exporte pas en classeur.";

    public const string SansGreffe = "Aucun greffe n'est ouvert dans cette session : la liste ne s'exporte pas en classeur.";

    [JSInvokable("Liste.ExporterClasseur")]
    public static Task<ClasseurListe> ExporterClasseur(string titre, string[] colonnes, string?[][] lignes)
        => ExporterAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, new ListeAExporter(titre, colonnes, lignes));

    /// <summary>Le classeur de <paramref name="liste"/> produit par <paramref name="serveur"/> pour <paramref name="greffe"/>.</summary>
    public static async Task<ClasseurListe> ExporterAsync(ClientServeur? serveur, string? greffe, ListeAExporter liste, CancellationToken ct = default)
    {
        if (serveur is null) return new(null, null, SansServeur);
        if (string.IsNullOrWhiteSpace(greffe)) return new(null, null, SansGreffe);
        try
        {
            var classeur = await serveur.EnvoyerAsync<ListeAExporter, ClasseurExporte>(RoutesExports.ClasseurPour(greffe), liste, ct);
            return new(classeur.Fichier, Convert.ToBase64String(classeur.Contenu), null);
        }
        catch (ErreurServeur e)
        {
            return new(null, null, LectureEcransMain.MotifDuRefus(e) ?? e.CodeHttp switch
            {
                401 or 403 => $"Vous n'avez pas accès aux données du greffe {greffe} : la liste ne s'exporte pas.",
                404 => "Le serveur de RIG ne sait pas encore exporter une liste : il date d'avant cette fonction, il faut le relancer.",
                _ => $"Le serveur de RIG n'a pas rendu le classeur ({e.CodeHttp}).",
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new(null, null, $"Le serveur de RIG ne répond pas ({serveur.Adresse}, {e.GetType().Name}) : la liste ne s'exporte pas.");
        }
    }
}
