using System.IO;
using System.Text;
using System.Text.Json;

namespace RigV3Desktop.Pont;

/// <summary>
/// Une liste JSON a cote des reglages, que plusieurs fenetres de RIG ecrivent (la barre Jarvitel et la fenetre du carnet) :
/// un verrou par fichier, et une ecriture par remplacement, pour qu'un lecteur ne tombe jamais sur un fichier a moitie ecrit.
/// Sert au carnet Jarvitel (Pont/CarnetJarvitel.cs) et aux conversations avec Jarvitel (Pont/HistoriqueJarvitel.cs).
/// </summary>
internal static class FichierPartage
{
    /// <summary>La liste du fichier ; vide s'il n'existe pas encore. Un fichier illisible leve JsonException.</summary>
    public static List<T> Lire<T>(string chemin, JsonSerializerOptions options)
    {
        if (!File.Exists(chemin)) return [];
        return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(chemin, Encoding.UTF8), options) ?? [];
    }

    /// <summary>Applique <paramref name="changement"/> a la liste du fichier, sous verrou, puis la reecrit.</summary>
    public static TResultat Modifier<T, TResultat>(string chemin, JsonSerializerOptions options, Func<List<T>, TResultat> changement)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        using var verrou = Verrouiller(chemin + ".verrou");
        var liste = Lire<T>(chemin, options);
        var resultat = changement(liste);
        var provisoire = chemin + ".ecriture";
        File.WriteAllText(provisoire, JsonSerializer.Serialize(liste, options), new UTF8Encoding(false));
        File.Move(provisoire, chemin, overwrite: true);
        return resultat;
    }

    private static FileStream Verrouiller(string chemin)
    {
        for (var essai = 0; ; essai++)
        {
            try { return new FileStream(chemin, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException) when (essai < 40) { Thread.Sleep(50); }
        }
    }
}
