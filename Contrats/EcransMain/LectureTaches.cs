namespace RigV3.Contrats.EcransMain;

// Le widget « Mes tâches du jour » de l'accueil (Pont/WidgetsAccueil.cs), lu dans la base du greffe pour l'agent de la session
// (conv-2689, 17/12/2026). Le lecteur : Serveur/Socle/EcransMain/LectureTaches.cs.

/// <summary>L'adresse de la lecture : GET, ce qui attend l'agent de la session (<see cref="TachesLues"/>). Aucun paramètre ne désigne un autre agent.</summary>
public static class RoutesTaches
{
    public const string Taches = "/ecrans-main/{greffe}/taches";
}

/// <summary>Ce que la demande attend de l'agent.</summary>
public static class GestesTache
{
    /// <summary>Arrivée ou qualifiée à son nom : pas encore traitée.</summary>
    public const string Traiter = "traiter";
    /// <summary>Ouverte à son nom (DMND_EN_COURS) et pas refermée.</summary>
    public const string Terminer = "terminer";
    /// <summary>Interrompue.</summary>
    public const string Reprendre = "reprendre";
    /// <summary>En réclamation depuis plus de quinze jours : le déclarant n'a pas répondu.</summary>
    public const string Relancer = "relancer";
    /// <summary>Arrivée ou qualifiée sans agent : personne ne l'a prise.</summary>
    public const string Prendre = "prendre";
}

/// <summary>Une demande qui attend l'agent, ou que personne n'a prise.</summary>
/// <param name="Traitement">Le code du traitement (DMND_CODE_PROSS).</param>
/// <param name="Geste">Ce qu'elle attend (<see cref="GestesTache"/>).</param>
/// <param name="Depuis">La date depuis laquelle elle attend : sa création, ou sa dernière modification si elle est interrompue ou en réclamation.</param>
public sealed record TacheLue(string Demande, string Nom, string Dossier, string Traitement, string TraitementLibelle, string Geste, DateTime Depuis);

/// <summary>Les demandes qui attendent l'agent, puis celles que personne n'a prises, de la plus ancienne à la plus récente (au plus le
/// plafond), et leur total.</summary>
public sealed record TachesLues(TacheLue[] Lignes, int Total);
