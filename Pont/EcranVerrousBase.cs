using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'entrée de l'écran « Dossiers verrouillés » (web/src/ecrans/EcranVerrous.tsx). Plan « RIG v3 100 % fonctionnel », lot 9
/// (27/11/2026), sur la marche du lot 17 (Pont/LectureEcranMain.cs).
///
/// Branché au serveur, l'écran montre les demandes de RIG v2 qui VERROUILLENT leurs objets (Serveur/Socle/EcransMain/
/// LectureVerrous.cs : en cours, ou en attente, interrompue, en réclamation -- Demande.GetOldLock de RIG v2) : le dossier
/// (numéro indicatif de la demande), son nom, l'état, qui la tient (DMND_NOM_UTILISATEUR) et depuis combien de jours (date de
/// création). « Mon login » écarte les demandes de cet agent (<see cref="EstAMoi"/>), sauf « Inclure mes propres dossiers » -- la règle
/// de l'écran ; il part de l'agent connecté (<see cref="MonLogin"/>). Le point coloré : « attente » pour une demande en cours,
/// « alerte » pour une demande interrompue ou en réclamation, que RIG v2 garde verrouillée hors de toute session. SANS serveur :
/// la démonstration (Exemple), marquée « exemple ». En panne : le motif et aucune ligne.
/// </summary>
public static partial class EcranVerrous
{
    /// <summary>
    /// « Mon login » à l'ouverture de l'écran (TRA-007 CA06, lot 36 du plan « Reconstruction de RIG — phase 3 », 22/12/2026) : l'agent
    /// connecté, tel que ses demandes et ses affaires le portent. L'écran le montre ; l'agent peut taper un autre nom.
    /// </summary>
    [JSInvokable("EcranVerrous.MonLogin")]
    public static string MonLogin() => MonLoginDe(SessionAgent.Identite);

    /// <summary>
    /// Branché, le compte Windows que la session a transmis au serveur (<see cref="IdentiteAgent.Compte"/>, comme Accueil.Signature) :
    /// RIG v2 inscrit « POSTE/login » dans DMND_NOM_UTILISATEUR (Demande.MajUtilisateur, Demande.cs:608-619), la V3 aussi
    /// (Appelant.AuteurV2), et une affaire tenue porte ce compte (<see cref="AffaireVerrouillee.Compte"/>). Sans agent admis
    /// (démonstration) : la signature du compte de démonstration de départ (« R. VILAIN » pour rvilain, CompteRig.Signature), celle des
    /// demandes de JeuDemo que <see cref="Exemple"/> compare.
    /// </summary>
    public static string MonLoginDe(IdentiteAgent? session)
        => session is { Admis: true } i ? i.Compte : JeuDemo.Comptes[0].Signature;

    /// <summary>
    /// La demande inscrite au nom de <paramref name="utilisateur"/> (DMND_NOM_UTILISATEUR) est-elle à <paramref name="moi"/> ? Sans tenir
    /// compte de la casse : la valeur entière ; pour « POSTE/login » ou « POSTE/login/MOTEUR » (RIG v2, AuteurV2), le login seul, le poste
    /// changeant d'un serveur à l'autre ; et quand <paramref name="moi"/> est l'agent de la session, son nom affiché (« Prénom Nom »), que
    /// des gestes de la V3 inscrivent (EcritureRequisitions.cs:212). Un « Mon login » vide n'est personne.
    /// </summary>
    public static bool EstAMoi(string? utilisateur, string? moi, IdentiteAgent? session)
    {
        var nom = (moi ?? "").Trim();
        var ecrit = (utilisateur ?? "").Trim();
        if (nom.Length == 0 || ecrit.Length == 0) return false;
        bool Meme(string? a) => string.Equals(a?.Trim(), nom, StringComparison.OrdinalIgnoreCase);
        var morceaux = ecrit.Split('/');
        if (Meme(ecrit) || (morceaux.Length > 1 && Meme(morceaux[1]))) return true;
        return session is { Admis: true, Agent: { } agent } && (Meme(session.Compte) || Meme(agent.CompteWindows))
               && string.Equals(ecrit, agent.NomAffiche, StringComparison.OrdinalIgnoreCase);
    }

    [JSInvokable("EcranVerrous.Verrouilles")]
    public static Task<VueVerrous> Verrouilles(string utilisateur, bool moiCompris)
        => VerrouillesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, utilisateur, moiCompris, DateTime.Today);

    /// <summary>Les verrous du greffe <paramref name="greffe"/> (null serveur : la démonstration).</summary>
    public static async Task<VueVerrous> VerrouillesAsync(ClientServeur? serveur, string? greffe, string utilisateur, bool moiCompris, DateTime aujourdhui)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les dossiers verrouillés", (s, g) =>
            s.LireAsync<VerrousLus>(RoutesEcransMain.Pour(RoutesVerrous.Verrous, g)));
        if (lu.Mode == LectureEcransMain.Demo) return Exemple(utilisateur, moiCompris);
        if (lu.Valeur is not { } v) return new VueVerrous([], [], lu.Mode, lu.Message);
        var session = SessionAgent.Identite;
        LigneVerrou[] lignes =
        [
            .. v.Lignes
                .Where(d => moiCompris || !EstAMoi(d.Utilisateur, utilisateur, session))
                .Select(d => new LigneVerrou(d.Dossier.Length > 0 ? d.Dossier : d.Demande, d.Nom,
                    d.Etat == "En cours" ? "attente" : "alerte", $"{d.Etat} · {d.Traitement} ({d.Demande})", d.Utilisateur,
                    d.Creation is { } c ? Math.Max(0, (int)(aujourdhui.Date - c.Date).TotalDays) : 0)),
        ];
        return new VueVerrous(lignes, Detenteurs(lignes), lu.Mode, null);
    }

    // ---------------------------------------------------------------- TRA-007 : les AFFAIRES qu'un agent tient (lot 7 du plan « Reconstruction
    // de RIG — phase 3 », 18/12/2026). Une affaire (AFFRE_ID_UTLST_EN_COURS) reste verrouillee quand le poste qui la traitait s'est arrete en
    // chemin ; l'ecran les liste a cote des dossiers retenus et les libere (« Libération d'affaire » de RIG v2, fonction LIBAFFAIRE). Le
    // serveur : Serveur/Socle/Affaires/ModuleAffaires.cs, qui libere par l'ecrivain de l'ecran « Libérer une affaire » (PROC_LIBAFFAIRE).

    [JSInvokable("EcranVerrous.Affaires")]
    public static Task<VueAffairesTenues> Affaires(string utilisateur, bool moiCompris)
        => AffairesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, utilisateur, moiCompris);

    [JSInvokable("EcranVerrous.Liberer")]
    public static Task<ResultatGeste> Liberer(string[] ids)
        => EcranRechAffaires.EcrireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, RoutesSocleAffaires.Liberer, new LiberationAffaires(ids ?? []));

    /// <summary>Les affaires tenues du greffe <paramref name="greffe"/> ; « Mon login » ecarte celles de cet agent (son compte ou son nom, sans
    /// tenir compte de la casse), sauf « Inclure mes propres dossiers » -- la regle des dossiers retenus. Sans serveur : aucune (la
    /// demonstration n'a pas d'affaire tenue), en panne : le motif.</summary>
    public static async Task<VueAffairesTenues> AffairesAsync(ClientServeur? serveur, string? greffe, string utilisateur, bool moiCompris)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les affaires verrouillées", (s, g) =>
            s.EnvoyerAsync<object, AffairesVerrouillees>(RoutesSocleAffaires.Pour(RoutesSocleAffaires.Verrouillees, g), new { }));
        if (lu.Valeur is not { } v) return new VueAffairesTenues([], lu.Mode, lu.Message);
        var moi = (utilisateur ?? "").Trim();
        bool AMoi(AffaireVerrouillee a) => moi.Length > 0 && (string.Equals(a.Compte, moi, StringComparison.OrdinalIgnoreCase)
                                                               || string.Equals(a.TenuePar, moi, StringComparison.OrdinalIgnoreCase));
        return new VueAffairesTenues([.. v.Affaires.Where(a => moiCompris || !AMoi(a))], lu.Mode,
            v.Total > v.Affaires.Length ? $"Les {v.Affaires.Length} premières affaires sur {v.Total}." : null);
    }
}

/// <summary>Les affaires tenues que l'ecran montre, et d'ou elles viennent (Pont/LectureEcranMain.cs).</summary>
public sealed record VueAffairesTenues(AffaireVerrouillee[] Affaires, string Mode = "demo", string? Message = null);
