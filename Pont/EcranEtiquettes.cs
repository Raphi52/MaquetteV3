using System.Globalization;
using System.Net.Http;   // HttpRequestException : un projet WPF n'importe pas System.Net.Http d'office.
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// « ÉTIQUETTES DES DÉCLARATIONS » (PROC_RETIQ1) : ecran NEUF de la V3 (TRA-014, lot 37 du plan-78e3a1ea, 22/12/2026 ; mode d'emploi :
// docs/reconstruction/transverse-courriers.md). Le processus RETIQ1 de RIG v2, « Edition des étiquettes des inscriptions du RCS », range
// dans le menu RCS, sous-menu « Administration du RCS » (MENU_SOUSMENU_PROCESSUS de RIG_DEV : ADMI_RCS / RETIQ1) : le processus VB6 ETIQ1
// (ULT_0CCETIQ.cls) prend un jour (l'ULT 1DT06, pre-rempli) et edite une etiquette par inscription au RCS de ce jour. Ici : le jour, un bouton
// « Éditer les étiquettes », et la planche PDF que le SERVEUR produit (POST RoutesCourriers.Etiquettes, nature « declarations », moteur commun
// des documents) ouverte dans la visionneuse (web/src/plan/Visionneuse.tsx, VisionneuseDocument). Rien n'est ecrit : la planche est une
// lecture, comme l'etat que RIG v2 montre a l'ecran.
// Sans la fonction RETIQ1 de RIG v2 (le serveur le dit, RoutesDroits.Verifier), le bouton est grise avec le motif du serveur.
// La barre d'une instance (Pont/PlanTravailActions.cs) produit ses etiquettes par la meme lecture (PlancheAsync).
// ============================================================

/// <summary>L'ecran : <paramref name="Mode"/> de la lecture de son droit (« serveur », « demo », « sans-greffe », « refuse », « erreur »), le
/// jour propose (aaaa-mm-jj) et, sans la fonction RETIQ1, le refus de RIG v2 (<paramref name="Refus"/>) : le bouton est grise avec lui.</summary>
public sealed record VueEtiquettes(string Mode, string? Message, string Jour, string? Refus);

/// <summary>Une planche demandee au serveur : <paramref name="Mode"/> « serveur » (la planche est la), « refuse » (sans le droit de RIG v2,
/// 401/403 : <paramref name="Message"/> est le motif du serveur), « rejete » (400/422 : le refus de RIG v2, « Aucun élément trouvé »),
/// « erreur », « demo » ou « sans-greffe ».</summary>
public sealed record PlancheLue(string Mode, string? Message, PlancheEtiquettes? Planche);

public static class EcranEtiquettes
{
    /// <summary>Le code de l'ecran : le processus RETIQ1 de RIG v2 (PROCF_TYPE PROCVB6, sans DLL PROC_*).</summary>
    public const string Code = "PROC_RETIQ1";

    /// <summary>Le nom de l'ecran (menu, catalogue des ecrans).</summary>
    public const string NomEcran = "Étiquettes des déclarations";

    public const string Serveur = "serveur", Refuse = "refuse", Rejete = "rejete";

    [JSInvokable("EcranEtiquettes.Lire")]
    public static Task<VueEtiquettes> Lire() => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    [JSInvokable("EcranEtiquettes.Editer")]
    public static Task<PlancheLue> Editer(string jour) => EditerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, jour);

    /// <summary>
    /// L'ecran ouvert : le jour du jour, et le droit de l'agent (fonction RETIQ1) lu dans la base du greffe. RIG v2 pre-remplit la date de
    /// travail du processus (FonctionMoteur.DateTravail) ; RETIQ1 n'en a pas dans RIG_DEV (PROCF_CODE_DATE_TRAVAIL NULL) : le jour propose est
    /// celui du poste, modifiable (ecart nomme dans transverse-courriers.md).
    /// </summary>
    public static async Task<VueEtiquettes> LireAsync(ClientServeur? serveur, string? greffe)
    {
        const string fonction = RoutesCourriers.FonctionEtiquettesDeclarations;
        var jour = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "votre droit aux étiquettes",
            (s, g) => s.LireAsync<VerificationDroit>(RoutesDroits.Pour(RoutesDroits.Verifier, g) + "?fonction=" + Uri.EscapeDataString(fonction)));
        var message = lu.Mode == LectureEcransMain.Demo ? "Sans serveur RIG : les étiquettes se produisent dans la base du greffe, rien à éditer ici." : lu.Message;
        return new VueEtiquettes(lu.Mode, message, jour, lu is { DuServeur: true, Valeur.Autorise: false } ? DroitsDuMenu.Refus(fonction) : null);
    }

    /// <summary>« Éditer les étiquettes » : la planche des declarations inscrites au RCS le jour <paramref name="jour"/> (aaaa-mm-jj).</summary>
    public static Task<PlancheLue> EditerAsync(ClientServeur? serveur, string? greffe, string? jour)
        => PlancheAsync(serveur, greffe, new DemandeEtiquettes(RoutesCourriers.NatureDeclarations, Jour: jour));

    /// <summary>
    /// La planche que le serveur produit pour <paramref name="demande"/> (instances ou declarations), ou ce qu'il en dit : le refus de droit avec
    /// son motif (403), le refus de RIG v2 (422 « Aucun élément trouvé », jour ou instance manquants ; 400 nature inconnue), la panne -- jamais
    /// une planche de demonstration.
    /// </summary>
    internal static async Task<PlancheLue> PlancheAsync(ClientServeur? serveur, string? greffe, DemandeEtiquettes demande)
    {
        if (serveur is null) return new(LectureEcransMain.Demo, "Sans serveur RIG : les étiquettes se produisent dans la base du greffe.", null);
        if (string.IsNullOrWhiteSpace(greffe))
            return new("sans-greffe", "Aucun greffe n'est ouvert dans cette session : les étiquettes se produisent dans la base du greffe choisi à l'ouverture de RIG.", null);
        try
        {
            return new(Serveur, null, await serveur.EnvoyerAsync<DemandeEtiquettes, PlancheEtiquettes>(RoutesCourriers.EtiquettesPour(greffe), demande));
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403)
        {
            var fonction = string.Equals(demande.Nature, RoutesCourriers.NatureInstances, StringComparison.OrdinalIgnoreCase)
                ? RoutesCourriers.FonctionEtiquettesInstances : RoutesCourriers.FonctionEtiquettesDeclarations;
            return new(Refuse, LectureEcransMain.MotifDuRefus(e) ?? DroitsDuMenu.Refus(fonction), null);
        }
        catch (ErreurServeur e) when (e.CodeHttp is 400 or 422)
        {
            return new(Rejete, LectureEcransMain.MotifDuRefus(e) ?? $"Le serveur de RIG a refusé la planche ({e.CodeHttp}).", null);
        }
        catch (ErreurServeur e)
        {
            return new("erreur", LectureEcransMain.MotifDuRefus(e) ?? $"Le serveur de RIG n'a pas rendu la planche ({e.CodeHttp}) pour le greffe {greffe}.", null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new("erreur", $"Le serveur de RIG ne répond pas ({serveur.Adresse}).", null);
        }
    }

    /// <summary>« 1 étiquette », « 9 étiquettes ».</summary>
    public static string Nombre(int etiquettes) => etiquettes == 1 ? "1 étiquette" : $"{etiquettes} étiquettes";
}
