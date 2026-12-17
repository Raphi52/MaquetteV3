using System.Diagnostics;
using System.IO;

namespace RigV3Desktop.Pont;

/// <summary>
/// LES FICHIERS LUS DANS LA BASE D'UN GREFFE, posés sur le disque le temps de l'application pour que la page les affiche : un troisième
/// hôte virtuel (Pont/PageWeb.cs), comme celui des pièces jointes (PiecesJointes.Hote, Metier/ArbreGed.cs). Un dossier par application en
/// cours ; il part avec elle, et le suivant efface celui d'une application arrêtée net. Plan-000b8029, lot 5, 17/12/2026.
/// </summary>
public static class DocumentsDuGreffe
{
    public const string Hote = "documents.rigv3.example";

    private static readonly Lazy<string> DossierDuProcessus = new(Preparer);

    private static string Racine => Path.Combine(Path.GetTempPath(), "RigV3", "Documents");

    /// <summary>Le dossier servi à la page, créé à la première demande.</summary>
    public static string Dossier() => DossierDuProcessus.Value;

    /// <summary>Écrit un document et rend son chemin et son adresse dans la page ; deux lectures du même document ne s'écrasent pas.</summary>
    public static async Task<(string Chemin, string Adresse)> EcrireAsync(byte[] contenu, string extension)
    {
        var nom = $"{Guid.NewGuid():N}.{extension}";
        var chemin = Path.Combine(Dossier(), nom);
        await File.WriteAllBytesAsync(chemin, contenu);
        return (chemin, $"https://{Hote}/{nom}");
    }

    private static string Preparer()
    {
        foreach (var ancien in Directory.Exists(Racine) ? Directory.GetDirectories(Racine) : [])
            if (!int.TryParse(Path.GetFileName(ancien), out var pid) || !Vit(pid)) Effacer(ancien);
        var dossier = Path.Combine(Racine, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dossier);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Effacer(dossier);
        return dossier;
    }

    private static bool Vit(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (ArgumentException) { return false; }   // aucun processus à ce numéro
    }

    /// <summary>Un fichier encore ouvert par la page reste ; l'application suivante l'efface.</summary>
    private static void Effacer(string dossier)
    {
        try { Directory.Delete(dossier, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine($"Documents du greffe non effacés ({dossier}) : {e.Message}"); }
    }
}
