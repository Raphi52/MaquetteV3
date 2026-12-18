using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que le panneau d'analyse recoit (web/src/ecrans/analyseDca/PanneauAnalyseDca.tsx) : le mode, le motif hors « serveur », la valeur.
///   « serveur »     la valeur vient de la base V3 du greffe de la session ;
///   « demo »        sans serveur (pas de RIGV3_SERVEUR) : aucune analyse, le motif le dit ;
///   « sans-greffe » un serveur, mais aucun greffe ouvert ;
///   « refuse »      le serveur refuse l'agent dans ce greffe (401 / 403) ;
///   « refus »       le serveur refuse la demande et dit pourquoi (400 / 404 avec motif : flux ou dossier introuvable, analyse perimee,
///                   controle inconnu, commentaire trop long...) ;
///   « erreur »      greffe hors catalogue, base muette, serveur absent ou d'avant ces routes.
/// </summary>
public sealed record VueAnalyseDca<T>(string Mode, string? Message, T? Valeur) where T : class;

/// <summary>
/// L'ANALYSE D'UN DEPOT DE COMPTES ANNUELS DEMATERIALISE dans l'ecran DCA (lot 5 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md).
/// Le panneau de l'etape « Pièces jointes » (PROC_DCA, origine « Dématérialisé (INPI, CREFO) ») appelle les routes du serveur
/// (Contrats/Socle/AnalyseDepots.cs, publiees par Serveur/Socle/AnalyseDepots/ModuleAnalyseDepots.cs) pour le greffe de la session :
///   - <see cref="Flux"/>    les flux DCA du dossier saisi (numero de gestion ou SIREN), pour trouver le flux a analyser ;
///   - <see cref="Lire"/>    la derniere analyse du flux, perimee ou non ;
///   - <see cref="Lancer"/>  lance l'analyse (202 « EnCours » : le panneau relit par <see cref="Lire"/>) ; forcer = « Relancer » ;
///   - <see cref="DonnerAvis"/> l'avis de l'agent sur un controle (d'accord ou pas, commentaire).
/// Rien n'est calcule ici : verdicts, synthese, peremption et texte de reclamation sont ceux du serveur. Sans serveur, rien n'est invente.
/// </summary>
public static class AnalyseDca
{
    [JSInvokable("AnalyseDca.Flux")]
    public static Task<VueAnalyseDca<FluxDuDossier>> Flux(string dossier) => FluxAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, dossier);

    [JSInvokable("AnalyseDca.Lire")]
    public static Task<VueAnalyseDca<AnalyseDuFlux>> Lire(int flux) => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, flux);

    [JSInvokable("AnalyseDca.Lancer")]
    public static Task<VueAnalyseDca<AnalyseDuFlux>> Lancer(int flux, bool forcer) => LancerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, flux, forcer);

    [JSInvokable("AnalyseDca.DonnerAvis")]
    public static Task<VueAnalyseDca<AnalyseDuFlux>> DonnerAvis(int idAnalyse, string controle, bool dAccord, string? commentaire)
        => DonnerAvisAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, idAnalyse, controle, dAccord, commentaire);

    public static Task<VueAnalyseDca<FluxDuDossier>> FluxAsync(ClientServeur? serveur, string? greffe, string? dossier)
        => AppelerAsync(serveur, greffe, "les flux du dossier",
            (s, g) => s.LireAsync<FluxDuDossier>(RoutesAnalyseDepots.PourDossier(g, (dossier ?? "").Trim())));

    public static Task<VueAnalyseDca<AnalyseDuFlux>> LireAsync(ClientServeur? serveur, string? greffe, int flux)
        => AppelerAsync(serveur, greffe, "l'analyse du dépôt",
            (s, g) => s.LireAsync<AnalyseDuFlux>(RoutesAnalyseDepots.PourFlux(g, flux)));

    public static Task<VueAnalyseDca<AnalyseDuFlux>> LancerAsync(ClientServeur? serveur, string? greffe, int flux, bool forcer)
        => AppelerAsync(serveur, greffe, "l'analyse du dépôt",
            (s, g) => s.EnvoyerAsync<object?, AnalyseDuFlux>(RoutesAnalyseDepots.PourFlux(g, flux) + (forcer ? "?forcer=true" : ""), null));

    public static Task<VueAnalyseDca<AnalyseDuFlux>> DonnerAvisAsync(ClientServeur? serveur, string? greffe, int idAnalyse, string? controle, bool dAccord,
                                                                    string? commentaire)
        => AppelerAsync(serveur, greffe, "l'avis",
            (s, g) => s.EnvoyerAsync<AvisEnvoye, AnalyseDuFlux>(RoutesAnalyseDepots.PourAvis(g),
                new AvisEnvoye(idAnalyse, controle, dAccord, string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim())));

    /// <summary>L'appel sur le serveur et le greffe de la session, avec le mode et le motif d'un echec (en-tete de <see cref="VueAnalyseDca{T}"/>).</summary>
    public static async Task<VueAnalyseDca<T>> AppelerAsync<T>(ClientServeur? serveur, string? greffe, string quoi, Func<ClientServeur, string, Task<T>> appel)
        where T : class
    {
        if (serveur is null)
            return new(LectureEcransMain.Demo, $"RIG n'est pas branché sur la base d'un greffe : {quoi} se lit sur le serveur de RIG, rien n'est analysé ici.", null);
        if (string.IsNullOrWhiteSpace(greffe))
            return new("sans-greffe", $"Aucun greffe n'est ouvert dans cette session : {quoi} se lit dans la base du greffe choisi à l'ouverture de RIG.", null);
        try
        {
            return new("serveur", null, await appel(serveur, greffe));
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403)
        {
            return new("refuse", MotifDuRefus(e) ?? $"Vous n'avez pas accès aux données du greffe {greffe}.", null);
        }
        catch (ErreurServeur e) when (e.CodeHttp is 400 or 404 && MotifDuRefus(e) is { } motif)
        {
            return new("refus", motif, null);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return new("erreur", e is not ErreurServeur s ? $"Le serveur de RIG ne répond pas ({serveur.Adresse}, {e.GetType().Name})."
                : s.CodeHttp switch
                {
                    404 => $"Le serveur de RIG ne sait pas encore lire {quoi} : il date d'avant cette fonction, il faut le relancer.",
                    503 => MotifDuRefus(s) ?? $"La base du greffe {greffe} ne répond pas. Réessayez dans un instant ou appelez l'assistance d'Amitel.",
                    _ => $"Le serveur de RIG n'a pas rendu {quoi} ({s.CodeHttp}).",
                }, null);
        }
    }

    /// <summary>Le motif d'un refus du serveur (corps <see cref="RefusGreffe"/>) ; null sans corps lisible.</summary>
    private static string? MotifDuRefus(ErreurServeur e)
    {
        if (string.IsNullOrWhiteSpace(e.Corps)) return null;
        try { return JsonSerializer.Deserialize<RefusGreffe>(e.Corps, Repartiteur.Json)?.Motif; }
        catch (JsonException) { return null; }
    }
}
