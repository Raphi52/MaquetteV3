using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Les modeles du greffe. <paramref name="Mode"/> : « serveur », « demo » (sans RIGV3_SERVEUR), « sans-greffe », « refuse » ou « erreur ».</summary>
public sealed record VueModelesCourriers(string Mode, string? Message, ModeleCourrierResume[] Modeles);

/// <summary>Un modele ouvert, ou la raison de son absence.</summary>
public sealed record VueModeleCourrier(string? Message, ModeleDeCourrier? Modele);

/// <summary>Le modele rempli avec les editions demandees, ou la raison de l'echec.</summary>
public sealed record VueLettresRemplies(string? Message, LettreRemplie[] Lettres);

/// <summary>Ce qu'est devenu un enregistrement : le message a montrer, et la version creee s'il a reussi.</summary>
public sealed record ResultatVersionCourrier(bool Ok, string Message, VersionEnregistree? Version);

/// <summary>Ce qu'est devenue la creation ou le retrait d'un courrier : le message a montrer, et son code s'il a ete cree.</summary>
public sealed record ResultatCourrierNeuf(bool Ok, string Message, string? Code = null);

/// <summary>
/// Pont de l'ecran « Modèles de courriers » (web/src/ecrans/EcranModelesCourriers.tsx), ecran NEUF de la V3 (conv-3050, conv-3072) : les courriers du greffe se
/// modifient, et se creent, dans l'application, sans Word. Les modeles, leurs versions et les vrais dossiers viennent du serveur (RoutesModelesCourriers,
/// Serveur/Socle/Editions/ModelesCourriers.cs) ; l'enregistrement y est reserve a la fonction MAQUETTE. Sans RIGV3_SERVEUR, l'ecran le dit : un modele est une
/// donnee du greffe, il n'y en a pas d'exemple dans le code.
/// L'ecran est la feuille imprimee (demande du 21/12/2026 : « ce que j'ai a l'ecran doit ressembler exactement a ce qui va sortir de l'imprimante ») ;
/// l'aperçu PDF est donc fabrique par le MEME moteur que l'ecran et que l'impression (celui de la page WebView2, PrintToPdfAsync), sur la feuille que la page
/// lui prepare, jamais par Word : la mise en page ne peut pas changer en route.
/// </summary>
public static class EcranModelesCourriers
{
    /// <summary>Le code de l'ecran au menu (sans fiche V2 : MenuGestesCheck le range dans ses ecrans neufs).</summary>
    public const string Code = "PROC_MODELES_COURRIERS";

    public const string NomEcran = "Modèles de courriers";

    [JSInvokable("EcranModelesCourriers.Ouvrir")]
    public static Task<VueModelesCourriers> Ouvrir() => OuvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    [JSInvokable("EcranModelesCourriers.Modele")]
    public static Task<VueModeleCourrier> Modele(string code, int? version) => ModeleAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, code, version);

    /// <summary>Les paragraphes du modele que d'autres modeles portent aussi ; vide si le serveur ne repond pas (l'ecran ne les propose alors pas).</summary>
    [JSInvokable("EcranModelesCourriers.Passages")]
    public static async Task<PassageCommun[]> Passages(string code)
    {
        if (ClientServeur.Actif is not { } serveur || SessionAgent.CodeGreffe is not { Length: > 0 } greffe) return [];
        try { return await serveur.LireAsync<PassageCommun[]>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Passages, greffe, code)); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return []; }
    }

    [JSInvokable("EcranModelesCourriers.Remplir")]
    public static Task<VueLettresRemplies> Remplir(string code, string? corps, string[] dossiers)
        => RemplirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, new DemandeRemplissage(code, corps, dossiers));

    /// <summary>Les dossiers du greffe que ce numero ou ce nom designe, pour remplir un courrier cree dans l'application ; null si le serveur ne repond pas.</summary>
    [JSInvokable("EcranModelesCourriers.Dossiers")]
    public static async Task<DossierCourrier[]?> Dossiers(string code, string recherche)
    {
        if (ClientServeur.Actif is not { } serveur || SessionAgent.CodeGreffe is not { Length: > 0 } greffe) return null;
        try { return await serveur.LireAsync<DossierCourrier[]>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Dossiers, greffe, code) + "&recherche=" + Uri.EscapeDataString(recherche ?? "")); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return null; }
    }

    [JSInvokable("EcranModelesCourriers.Creer")]
    public static Task<ResultatCourrierNeuf> Creer(SaisieCourrierNeuf saisie) => CreerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, saisie);

    [JSInvokable("EcranModelesCourriers.Retirer")]
    public static Task<ResultatCourrierNeuf> Retirer(string code, bool retire) => RetirerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, new SaisieRetraitCourrier(code, retire));

    [JSInvokable("EcranModelesCourriers.Enregistrer")]
    public static Task<ResultatVersionCourrier> Enregistrer(SaisieVersionModele saisie) => EnregistrerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, saisie);

    public static async Task<VueModelesCourriers> OuvrirAsync(ClientServeur? serveur, string? greffe)
    {
        if (serveur is null) return new("demo", "Démonstration : les modèles de courriers se lisent dans la base du greffe. Ouvrez RIG branché sur son serveur.", []);
        if (string.IsNullOrWhiteSpace(greffe)) return new("sans-greffe", "Aucun greffe n'est ouvert dans cette session.", []);
        try { return new("serveur", null, await serveur.LireAsync<ModeleCourrierResume[]>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modeles, greffe))); }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403) { return new("refuse", Motif(serveur, e), []); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new("erreur", Motif(serveur, e), []); }
    }

    public static async Task<VueModeleCourrier> ModeleAsync(ClientServeur? serveur, string? greffe, string code, int? version)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new("Aucun serveur n'est branché.", null);
        try { return new(null, await serveur.LireAsync<ModeleDeCourrier>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Modele, greffe, code, version))); }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new(Motif(serveur, e), null); }
    }

    public static async Task<VueLettresRemplies> RemplirAsync(ClientServeur? serveur, string? greffe, DemandeRemplissage demande)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new("Aucun serveur n'est branché.", []);
        try
        {
            return new(null, await serveur.EnvoyerAsync<DemandeRemplissage, LettreRemplie[]>(
                RoutesModelesCourriers.Pour(RoutesModelesCourriers.Remplissage, greffe), demande));
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new(Motif(serveur, e), []); }
    }

    public static async Task<ResultatVersionCourrier> EnregistrerAsync(ClientServeur? serveur, string? greffe, SaisieVersionModele saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new(false, "Aucun serveur n'est branché : rien n'est enregistré.", null);
        try
        {
            var v = await serveur.EnvoyerAsync<SaisieVersionModele, VersionEnregistree>(
                RoutesModelesCourriers.Pour(RoutesModelesCourriers.Versions, greffe), saisie with { Ecran = NomEcran });
            var autres = v.AutresModeles.Length;
            return new(true, $"Version {v.Numero} enregistrée." + (autres == 0 ? "" : $" Le passage commun est changé aussi dans {autres} autre{(autres > 1 ? "s" : "")} modèle{(autres > 1 ? "s" : "")}."), v);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new(false, "Rien n'est enregistré : " + Motif(serveur, e), null); }
    }

    public static async Task<ResultatCourrierNeuf> CreerAsync(ClientServeur? serveur, string? greffe, SaisieCourrierNeuf saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new(false, "Aucun serveur n'est branché : aucun courrier n'est créé.");
        try
        {
            var cree = await serveur.EnvoyerAsync<SaisieCourrierNeuf, CourrierCree>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Neufs, greffe), saisie with { Ecran = NomEcran });
            return new(true, $"« {saisie.Libelle.Trim()} » est créé : les agents le trouvent déjà dans leurs dossiers.", cree.Code);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new(false, "Aucun courrier n'est créé : " + Motif(serveur, e)); }
    }

    public static async Task<ResultatCourrierNeuf> RetirerAsync(ClientServeur? serveur, string? greffe, SaisieRetraitCourrier saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe)) return new(false, "Aucun serveur n'est branché.");
        try
        {
            await serveur.EnvoyerAsync<SaisieRetraitCourrier, CourrierCree>(RoutesModelesCourriers.Pour(RoutesModelesCourriers.Retrait, greffe), saisie with { Ecran = NomEcran });
            return new(true, saisie.Retire ? "Ce courrier est retiré : les dossiers ne le proposent plus. Les lettres déjà écrites restent." : "Ce courrier est de nouveau proposé dans les dossiers.", saisie.Code);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException) { return new(false, "Rien n'est changé : " + Motif(serveur, e)); }
    }

    /// <summary>Ce que l'agent lit d'un refus ou d'une panne : le motif du serveur s'il en donne un.</summary>
    private static string Motif(ClientServeur serveur, Exception e)
    {
        if (e is ErreurServeur { Corps: { Length: > 0 } corps })
        {
            try { if (JsonSerializer.Deserialize<RefusGreffe>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Motif is { Length: > 0 } motif) return motif; }
            catch (JsonException) { }
        }
        return $"le serveur de RIG ne répond pas ({serveur.Adresse}, {(e as ErreurServeur)?.CodeHttp.ToString() ?? e.GetType().Name}).";
    }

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
