using System.IO;
using System.Windows.Media.Imaging;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>
/// LES PAGES D'UN TIFF pour « Voir une image » (plan « RIG v3 complet », lot 17, 28/11/2026). Le serveur rend le fichier tel que la GED
/// le porte (Serveur/Socle/EcransGeneres/FichierGed.cs) ; un TIFF, la fenetre ne sait pas l'afficher (le navigateur de WebView2 ne lit
/// pas ce format). RIG v2 en montre les pages une a une (Ult_ImageBox.NbPages et NextPage, RigAutomate\ULT\Ult_ImageBox.cs:52-58,
/// :856-877 ; la navigation n'apparait qu'au-dela d'une page, OPE_IMAGE.cs:28-36) : le pont decoupe donc le TIFF en ses images
/// (le decodeur TIFF de Windows, celui de WPF), une page PNG chacune, dans l'ordre du fichier. Tout autre document passe tel quel.
/// HORS de Pont/EcransGeneres/ (lot 23 du plan, 29/11/2026) : ce dossier se compile SANS WPF (les bancs SocleBetaCheck et
/// SoclePreferencesCheck le prennent en entier, en net10.0) ; le decodeur TIFF est du WPF. Il est appele par Pont/EcranGenere.cs.
/// </summary>
public static class PagesImage
{
    /// <summary>La fiche, son TIFF decoupe en pages PNG ; telle quelle sinon. Un TIFF illisible ne montre aucune page, et le dit.</summary>
    public static FicheEcran EnPages(FicheEcran fiche)
    {
        if (fiche.Document is not { Type: "image/tiff", Pages: [var tiff] }) return fiche;
        try
        {
            var decodeur = new TiffBitmapDecoder(new MemoryStream(tiff), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var pages = decodeur.Frames.Select(image =>
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using var sortie = new MemoryStream();
                png.Save(sortie);
                return sortie.ToArray();
            }).ToArray();
            return fiche with { Document = new DocumentFiche("image/png", pages) };
        }
        catch (Exception e) when (e is FileFormatException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return fiche with { Document = new DocumentFiche("image/tiff", [], $"Le TIFF de la GED est illisible ({e.Message}).") };
        }
    }
}
