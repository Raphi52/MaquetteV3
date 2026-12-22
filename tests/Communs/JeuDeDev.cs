namespace RigV3.Bancs;

/// <summary>LE JEU DE DEVELOPPEMENT QU'UN BANC LIT (serveur, copie V2, base V3) : celui du poste (donnees-dev.ps1), ou celui que RIGV3_DONNEES_DEV designe -- une copie
/// jetable, pour comparer une copie de travail dont les migrations ne sont pas encore dans le jeu partage.</summary>
internal static class JeuDeDev
{
    public static string Fichier => Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } autre ? autre
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
}
