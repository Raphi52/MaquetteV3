using System.Globalization;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// L'IMPRIMANTE PHYSIQUE telle que le service d'impression de la V3 la voit (SED-004 a SED-007, lot 13 du plan-78e3a1ea) : un envoi = un PDF
/// deja assemble, pour l'imprimante physique de ce nom (IMPED_NOM_PHYSIQUE, la file Windows du serveur d'impression dans RIG v2). Rend ou le
/// travail est parti ; leve <see cref="IOException"/> quand il ne part pas (le groupe passe alors en erreur, comme au service de RIG v2).
/// </summary>
public interface IImprimantePhysique
{
    /// <summary>Ce que l'imprimante dit d'elle-meme dans un message (« imprimante simulée (fichier) »).</summary>
    string Nature { get; }

    /// <summary>Rien ne sort sur papier : la page le dit avant que l'agent imprime.</summary>
    bool Simulee { get; }

    /// <summary>Envoie <paramref name="pdf"/> sur l'imprimante <paramref name="physique"/> sous le titre <paramref name="titre"/>, a l'instant
    /// <paramref name="maintenant"/> du geste (l'heure du greffe, SED-015 CA05) ; rend la sortie.</summary>
    Task<string> ImprimerAsync(string physique, string titre, byte[] pdf, DateTime maintenant, CancellationToken ct);
}

/// <summary>
/// L'IMPRESSION PHYSIQUE SIMULEE (le defaut ; la vraie : <see cref="ImprimanteWindows"/>) : une « imprimante fichier ». Chaque envoi est ECRIT, tel qu'il partirait, dans le dossier de
/// l'imprimante physique sous <see cref="Dossier"/> (un sous-dossier par imprimante : « &lt;dossier&gt;\&lt;imprimante&gt;\&lt;horodatage&gt;
/// &lt;titre&gt;.pdf », horodate a l'heure du geste, donc du greffe). Le reglage <see cref="CleDossier"/> le choisit ; sans lui, %LOCALAPPDATA%\RigV3\Imprimantes.
///
/// POURQUOI : RIG v2 envoie le PostScript ou le PDF au spouleur Windows de son serveur d'impression (ImpressionPdfTools, PrintVintasoft,
/// GestionnaireImpressions) ou a PaperCut ; ni l'un ni l'autre n'est joignable depuis un poste de developpement, et la V3 n'a pas encore de
/// serveur d'impression chez Amitel. La simulation garde TOUT le reste reel (groupes, phases, documents produits par le moteur commun, PDF
/// assemble, travail d'impression, retenue PaperCut) : seul le dernier pas -- remettre le PDF a une file Windows -- est remplace par un
/// fichier qu'on peut ouvrir. Docs : docs/reconstruction/editions-impression.md, « Impression simulee ».
/// </summary>
public sealed class ImprimanteFichier(string dossier) : IImprimantePhysique
{
    /// <summary>Le reglage du dossier ou l'imprimante simulee ecrit (appsettings, variable RigV3__Impression__Dossier...).</summary>
    public const string CleDossier = "Impression:Dossier";

    /// <summary>Le dossier par defaut : %LOCALAPPDATA%\RigV3\Imprimantes.</summary>
    public static string DossierParDefaut
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "Imprimantes");

    /// <summary>Le dossier racine des imprimantes simulees.</summary>
    public string Dossier { get; } = string.IsNullOrWhiteSpace(dossier) ? DossierParDefaut : dossier;

    public string Nature => "imprimante simulée (fichier)";
    public bool Simulee => true;

    /// <summary>Le dossier de l'imprimante <paramref name="physique"/> (son nom, sans les caracteres qu'un nom de dossier refuse).</summary>
    public string DossierDe(string physique) => Path.Combine(Dossier, Nom(physique, 80));

    public async Task<string> ImprimerAsync(string physique, string titre, byte[] pdf, DateTime maintenant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(physique)) throw new IOException("Aucune imprimante physique : rien n'est envoyé.");
        if (pdf.Length == 0) throw new IOException("Rien à imprimer : le document assemblé est vide.");
        var chemin = CheminLibre(physique, titre, maintenant);
        await File.WriteAllBytesAsync(chemin, pdf, ct);
        return chemin;
    }

    /// <summary>Un chemin libre pour cet envoi, son dossier cree (aussi celui de <see cref="ImprimanteWindows"/> pour une file qui ecrit un fichier).</summary>
    internal string CheminLibre(string physique, string titre, DateTime maintenant)
    {
        var dossierImprimante = DossierDe(physique);
        Directory.CreateDirectory(dossierImprimante);
        var horodatage = maintenant.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var chemin = Path.Combine(dossierImprimante, $"{horodatage} {Nom(titre, 60)}.pdf");
        for (var n = 2; File.Exists(chemin); n++) chemin = Path.Combine(dossierImprimante, $"{horodatage} {Nom(titre, 60)} ({n}).pdf");
        return chemin;
    }

    /// <summary><paramref name="texte"/> sans les caracteres interdits dans un nom de fichier, au plus <paramref name="taille"/> caracteres.</summary>
    private static string Nom(string texte, int taille)
    {
        var interdits = Path.GetInvalidFileNameChars();
        var propre = new string([.. (texte ?? "").Trim().Select(c => interdits.Contains(c) ? '_' : c)]);
        if (propre.Length == 0) propre = "impression";
        return propre.Length <= taille ? propre : propre[..taille];
    }
}
