using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Une lecture du traitement d'une demande : <paramref name="Mode"/> comme les ecrans faits main (Pont/LectureEcranMain.cs), le
/// motif d'une panne ou d'un refus, et la valeur lue (null hors « serveur »).</summary>
public sealed record VueTraitement<T>(string Mode, string? Message, T? Valeur) where T : class;

/// <summary>
/// L'entree de l'ecran « Demandes » (web/src/ecrans/EcranDemandes.tsx) : la base du greffe de la session, lue par le serveur
/// (Serveur/Socle/EcransMain/LectureDemandes.cs, filtres de RIG v2 cites), et la demonstration (EcranDemandes.Exemple)
/// seulement SANS serveur. Plan « RIG v3 100 % fonctionnel », lot 17 (26/11/2026) : jusqu'ici l'ecran montrait JeuDemo meme
/// branche au serveur de dev.
///
/// Les dossiers « valides » au controle final (<c>valides</c>) sont ceux de la demonstration (la coquille les calcule sur
/// JeuDemo) : dans la base, l'etat de la demande est celui de RIG v2 (DMND_ETAT_DEMANDE), ils ne s'y appliquent pas.
/// « Alerte » n'a pas de colonne dans RIG v2 (DemandeDataGridView.cs ne colore aucune ligne ; l'alerte de RIG v2 est une
/// requete de l'accueil, MetierProcDemande.cs:196-210) : une demande lue n'est jamais en alerte.
///
/// Le geste « Supprimer l'état en cours » (menu de la grille de RIG v2) s'ecrit dans la base du greffe par le serveur
/// (<see cref="SupprimerEtatEnCoursAsync"/>, Serveur/Socle/EcransMain/EcritureDemandes.cs) ; sans serveur, rien n'est ecrit
/// (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026).
/// </summary>
public static partial class EcranDemandes
{
    [JSInvokable("EcranDemandes.Trouver")]
    public static Task<VueDemandes> Trouver(CriteresDemandes criteres, string[] valides)
        => TrouverAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres, valides);

    /// <summary>« Supprimer l'état en cours » de la demande <paramref name="numero"/> : elle n'est plus en cours, son etat ne
    /// change pas.</summary>
    [JSInvokable("EcranDemandes.SupprimerEtatEnCours")]
    public static Task<ResultatGeste> SupprimerEtatEnCours(string numero)
        => SupprimerEtatEnCoursAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, numero);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static async Task<ResultatGeste> SupprimerEtatEnCoursAsync(ClientServeur? serveur, string? greffe, string? numero)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        if (string.IsNullOrWhiteSpace(numero))
            return new ResultatGeste(false, "Aucune demande choisie : rien n'est modifié.");
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesDemandes.SupprimerEtatEnCours, greffe),
            new GesteEcran(TypeGeste.Agir, [numero.Trim()], new Dictionary<string, string>()) { Nom = "Supprimer l'état en cours" });
    }

    // ---------------------------------------------------------------- le traitement d'une demande (lot 2 du plan « Reconstruction de RIG —
    // phase 3 », 18/12/2026) : TRA-001 « Modifier la demande », TRA-002 « Rapport » et « Activité des agents », TRA-021 « Traiter » et
    // « Interrompre » (Etapes.tsx). Le serveur : Serveur/Socle/Demandes/ModuleDemandes.cs ; ses regles et leurs sources V2 y sont citees.
    // Sans serveur, rien n'est lu ni ecrit : la demonstration le dit.

    [JSInvokable("EcranDemandes.Fiche")]
    public static Task<VueTraitement<FicheDemande>> Fiche(string numero)
        => LireTraitementAsync<DemandeVisee, FicheDemande>(ClientServeur.Actif, SessionAgent.CodeGreffe, "la demande", RoutesSocleDemandes.Fiche,
                                                           new DemandeVisee(numero ?? ""));

    /// <summary>La fiche de « Corriger la demande » (XDEMANDE) : ses etats et ses champs propres.</summary>
    [JSInvokable("EcranDemandes.FicheCorrection")]
    public static Task<VueTraitement<FicheDemande>> FicheCorrection(string numero)
        => LireTraitementAsync<DemandeVisee, FicheDemande>(ClientServeur.Actif, SessionAgent.CodeGreffe, "la demande", RoutesSocleDemandes.Fiche,
                                                           new DemandeVisee(numero ?? "") { Correction = true });

    /// <summary>La liasse XML de la demande (« fichiers EDI »), depuis « Corriger » (XDEMANDE) ou « Modifier » (MDEMANDE).</summary>
    [JSInvokable("EcranDemandes.Liasses")]
    public static Task<VueTraitement<LiassesDemande>> Liasses(string numero, bool correction)
        => LireTraitementAsync<DemandeVisee, LiassesDemande>(ClientServeur.Actif, SessionAgent.CodeGreffe, "la liasse de la demande", RoutesSocleDemandes.Liasses,
                                                             new DemandeVisee(numero ?? "") { Correction = correction });

    [JSInvokable("EcranDemandes.Historique")]
    public static Task<VueTraitement<HistoriqueDemande>> Historique(string numero)
        => LireTraitementAsync<DemandeVisee, HistoriqueDemande>(ClientServeur.Actif, SessionAgent.CodeGreffe, "le rapport de la demande",
                                                                RoutesSocleDemandes.Historique, new DemandeVisee(numero ?? ""));

    [JSInvokable("EcranDemandes.Activite")]
    public static Task<VueTraitement<ActiviteAgents>> Activite(RechercheActivite criteres)
        => LireTraitementAsync<RechercheActivite, ActiviteAgents>(ClientServeur.Actif, SessionAgent.CodeGreffe, "l'activité des agents",
                                                                  RoutesSocleDemandes.Activite, criteres);

    [JSInvokable("EcranDemandes.Corriger")]
    public static Task<ResultatDemande> Corriger(CorrectionDemande correction)
        => EcrireTraitementAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesSocleDemandes.Corriger, correction,
                                 m => new ResultatDemande(false, m));

    [JSInvokable("EcranDemandes.Interrompre")]
    public static Task<ResultatDemande> Interrompre(string numero, int etape, string saisie)
        => EcrireTraitementAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesSocleDemandes.Interrompre,
                                 new InterruptionDemande(numero ?? "", etape, saisie ?? "{}"), m => new ResultatDemande(false, m));

    [JSInvokable("EcranDemandes.Reprendre")]
    public static Task<RepriseDemande> Reprendre(string numero)
        => EcrireTraitementAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesSocleDemandes.Reprendre, new DemandeVisee(numero ?? ""),
                                 m => new RepriseDemande(false, m));

    /// <summary>Une lecture du traitement sur <paramref name="serveur"/> : son mode (« serveur », « demo », « refuse »...) et son motif.</summary>
    public static async Task<VueTraitement<T>> LireTraitementAsync<TDemande, T>(ClientServeur? serveur, string? greffe, string quoi, string route,
                                                                              TDemande demande) where T : class
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, quoi, (s, g) => s.EnvoyerAsync<TDemande, T>(RoutesSocleDemandes.Pour(route, g), demande));
        return lu.Mode == LectureEcransMain.Demo
            ? new VueTraitement<T>(lu.Mode, $"{EcranGenere.Demonstration} : {quoi} se lit dans la base d'un greffe.", null)
            : new VueTraitement<T>(lu.Mode, lu.Message, lu.Valeur);
    }

    /// <summary>
    /// Un geste du traitement sur <paramref name="serveur"/> : ce qu'il rend, le refus de RIG v2 (422) tel quel, le motif d'un droit manquant
    /// (403) ou d'une demande absente (404), ou la panne -- jamais un faux succes. Sans serveur ni greffe : « Démonstration », rien d'ecrit.
    /// </summary>
    public static async Task<T> EcrireTraitementAsync<TDemande, T>(ClientServeur? serveur, string? greffe, string route, TDemande demande,
                                                                   Func<string, T> refus) where T : class
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return refus($"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.");
        try
        {
            return await serveur.EnvoyerAsync<TDemande, T>(RoutesSocleDemandes.Pour(route, greffe), demande);
        }
        catch (ErreurServeur e) when (e.CodeHttp == 422 && LireCorps<T>(e.Corps) is { } r)
        {
            return r;
        }
        catch (ErreurServeur e) when (e.CodeHttp is 401 or 403 or 404)
        {
            return refus(LireCorps<RefusGreffe>(e.Corps)?.Motif ?? $"Vous n'avez pas accès aux données du greffe {greffe}. Rien n'est enregistré.");
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            return refus($"Rien n'est enregistré : le serveur de RIG ne répond pas ({e.GetType().Name}).");
        }
    }

    private static T? LireCorps<T>(string? corps) where T : class
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<T>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }

    /// <summary>Les demandes du greffe <paramref name="greffe"/> lues sur <paramref name="serveur"/> (null : la demonstration).</summary>
    public static async Task<VueDemandes> TrouverAsync(ClientServeur? serveur, string? greffe, CriteresDemandes c, string[] valides)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les demandes", (s, g) =>
            s.EnvoyerAsync<RechercheDemandes, DemandesLues>(RoutesEcransMain.Pour(RoutesEcransMain.Demandes, g),
                new RechercheDemandes(c.CritDemande, c.CritClient, c.CritProcessus, c.CritDu, c.CritAu, c.CritEtats ?? [],
                                      c.CritEnCours, Math.Clamp(c.CritTopMax, 1, RoutesEcransMain.Plafond))));
        if (lu.Mode == LectureEcransMain.Demo) return Exemple(c, valides);
        if (lu.Valeur is not { } v) return new VueDemandes([], [], [], 0, [], lu.Mode, lu.Message);
        // « Alerte uniquement » : aucune demande lue n'est en alerte (voir l'en-tete), la liste est vide, pas toute la base.
        if (c.CritAlerte) return new VueDemandes(v.Traitements, v.Etats, [], 0, v.LibellesTraitements, lu.Mode);
        return new VueDemandes(
            v.Traitements, v.Etats,
            [.. v.Lignes.Select(d => new LigneDemande(
                d.Numero, d.Nom, d.Dossier, d.Siren, d.Client, d.Traitement, d.Etat, Statut: "", d.EnCours,
                Creation: d.Creation?.ToString("dd/MM/yyyy") ?? "", Validation: d.Validation?.ToString("dd/MM/yyyy") ?? "",
                d.Utilisateur, Alerte: false, d.TraitementLibelle))],
            v.Total, v.LibellesTraitements, lu.Mode);
    }
}
