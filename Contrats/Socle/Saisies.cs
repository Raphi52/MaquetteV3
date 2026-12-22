namespace RigV3.Contrats.Socle;

/// <summary>
/// Les adresses des saisies commencees de l'agent (SOC-030) : le serveur les publie (Serveur/Socle/Saisies/ModuleSaisies.cs),
/// le poste les appelle. Chaque adresse porte le greffe : les saisies vivent dans la base V3 de CE greffe. L'agent est celui de
/// la session Windows (SOC-001) : aucune adresse ne nomme un autre agent. 401 sans session, 403 compte refuse dans ce greffe,
/// 404 greffe absent du catalogue (ou serveur plus ancien : route inconnue), 503 base muette, 400 borne depassee
/// (<see cref="RefusGreffe"/> ; <see cref="BornesSaisies"/>).
/// </summary>
public static class RoutesSaisies
{
    /// <summary>GET : toutes les saisies de l'agent (<see cref="SaisiesAgent"/>) ; PUT <see cref="EnvoiSaisies"/> : pose ou
    /// remplace celles envoyees, toutes ou aucune (les autres ne bougent pas) ; rend le nombre de saisies changees (int).</summary>
    public const string Saisies = "/socle/{greffe}/saisies";

    /// <summary>POST <see cref="EffacementSaisies"/> : efface celles nommees ; rend le nombre de saisies effacees (int). Une saisie
    /// absente n'est pas une erreur. Un POST et non un DELETE : le contexte (SIREN, affaire) ne passe pas dans une adresse, que
    /// les journaux gardent.</summary>
    public const string Effacement = Saisies + "/effacement";

    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Ce que le serveur accepte ; au-dela, l'envoi entier est refuse (400) et rien n'est ecrit.</summary>
public static class BornesSaisies
{
    /// <summary>Colonnes soc.SaisieEnCours.Ecran et Contexte.</summary>
    public const int LongueurEcran = 60, LongueurContexte = 200;

    /// <summary>En caracteres, comme une preference (ServicePreferences.TailleMaxValeur).</summary>
    public const int TailleContenu = 256 * 1024;

    /// <summary>Saisies gardees par agent, et par envoi. Large : la borne n'arrete qu'un ecran qui en creerait en boucle.</summary>
    public const int SaisiesParAgent = 200;
}

/// <summary>Ce qui nomme une saisie de l'agent. Comparaison exacte, majuscules comprises.</summary>
/// <param name="Ecran">Le code de l'ecran.</param>
/// <param name="Contexte">L'affaire, le SIREN ou la fiche ; vide pour un ecran sans objet.</param>
public sealed record CleSaisie(string Ecran, string? Contexte);

/// <summary>Une saisie a garder. <paramref name="Contenu"/> : le JSON de l'ecran, que le serveur n'interprete pas.</summary>
public sealed record SaisieAGarder(string Ecran, string? Contexte, string Contenu);

/// <summary>Des saisies a garder, et le serveur RDS qui les envoie.</summary>
public sealed record EnvoiSaisies(IReadOnlyList<SaisieAGarder> Saisies, string? Serveur);

/// <summary>Les saisies a effacer (validees ou abandonnees).</summary>
public sealed record EffacementSaisies(IReadOnlyList<CleSaisie> Saisies);

/// <summary>Une saisie gardee.</summary>
/// <param name="CommenceeLe">Son premier envoi (heure du serveur de base de donnees).</param>
/// <param name="ModifieeLe">Son dernier changement : un envoi identique ne la rajeunit pas.</param>
/// <param name="ModifieeSur">Le serveur RDS de ce dernier changement.</param>
public sealed record SaisieGardee(string Ecran, string Contexte, string Contenu, DateTime CommenceeLe, DateTime ModifieeLe, string? ModifieeSur);

/// <summary>Les saisies de l'agent, de la plus ancienne modification a la plus recente.</summary>
public sealed record SaisiesAgent(IReadOnlyList<SaisieGardee> Saisies);
