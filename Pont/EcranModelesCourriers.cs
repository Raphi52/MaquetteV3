using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace RigV3Desktop.Pont;

/// <summary>
/// Pont de l'ecran « Modèles de courriers » (web/src/ecrans/EcranModelesCourriers.tsx), ecran NEUF de la V3, EN ESSAI (21/12/2026,
/// conv-3050) : l'editeur des courriers sans Word. L'ecran est la feuille imprimee (demande du 21/12/2026 : « ce que j'ai a l'ecran doit
/// ressembler exactement a ce qui va sortir de l'imprimante ») ; l'aperçu PDF est donc fabrique par le MEME moteur que l'ecran et que
/// l'impression (celui de la page WebView2, PrintToPdfAsync), sur la feuille que la page lui prepare (styles d'impression de l'ecran),
/// jamais par Word : la mise en page ne peut pas changer en route. Rien n'est lu ni ecrit en base.
/// </summary>
public static class EcranModelesCourriers
{
    /// <summary>Le code de l'ecran au menu (sans fiche V2 : MenuGestesCheck le range dans ses ecrans neufs).</summary>
    public const string Code = "PROC_MODELES_COURRIERS";

    /// <summary>Le dossier des aperçus PDF (fichiers temporaires de l'agent).</summary>
    public static string DossierApercus => Path.Combine(Path.GetTempPath(), "RigV3", "courriers");

    /// <summary>A4 en pouces (210 x 297 mm), l'unite des reglages d'impression de WebView2.</summary>
    public const double LargeurA4 = 210 / 25.4, HauteurA4 = 297 / 25.4;

    /// <summary>
    /// Imprime la feuille en PDF par le moteur de la page (A4, sans marge ajoutee : les marges sont celles de la feuille, sans en-tete ni
    /// pied du navigateur, sans fond), l'ouvre dans la visionneuse du poste et rend le chemin du fichier ; null sans fenetre ou si
    /// l'impression echoue. <paramref name="nom"/> : le nom du fichier sans extension (le dossier de la lettre), nettoye ici.
    /// </summary>
    [JSInvokable("EcranModelesCourriers.Pdf")]
    public static Task<string?> Pdf(string nom, bool ouvrir)
    {
        var app = Application.Current;
        if (app is null) return Task.FromResult<string?>(null);
        return app.Dispatcher.InvokeAsync(async () =>
        {
            var coeur = Coeur(app);
            if (coeur is null) return null;
            Directory.CreateDirectory(DossierApercus);
            var propre = string.Concat((nom ?? "").Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
            var chemin = Path.Combine(DossierApercus, $"courrier-{(propre.Length > 0 ? propre : "essai")}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
            var reglages = coeur.Environment.CreatePrintSettings();
            reglages.Orientation = CoreWebView2PrintOrientation.Portrait;
            reglages.PageWidth = LargeurA4;
            reglages.PageHeight = HauteurA4;
            reglages.MarginTop = reglages.MarginBottom = reglages.MarginLeft = reglages.MarginRight = 0;
            reglages.ScaleFactor = 1.0;
            reglages.ShouldPrintBackgrounds = false;
            reglages.ShouldPrintHeaderAndFooter = false;
            if (!await coeur.PrintToPdfAsync(chemin, reglages)) return null;
            if (ouvrir) Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true });
            return (string?)chemin;
        }).Task.Unwrap();
    }

    /// <summary>La page de la fenetre ou l'agent travaille (la fenetre active, sinon la fenetre principale).</summary>
    private static CoreWebView2? Coeur(Application app)
    {
        var fenetres = app.Windows.OfType<Window>().ToList();
        var fenetre = fenetres.FirstOrDefault(f => f.IsActive) ?? fenetres.OfType<MainWindow>().FirstOrDefault();
        return fenetre switch
        {
            MainWindow m => m.Vue.CoreWebView2,
            FenetreVue v => v.Vue.CoreWebView2,
            FenetreDocument d => d.Vue.CoreWebView2,
            _ => null,
        };
    }
}
