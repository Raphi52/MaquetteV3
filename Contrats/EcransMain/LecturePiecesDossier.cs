using System.Text.Json.Serialization;

namespace RigV3.Contrats.EcransMain;

// Les pièces d'un dossier RCS du greffe : l'arbre de sa page, son historique et ce que son aperçu peut ouvrir (plan-000b8029, lot 5,
// 17/12/2026). Le lecteur, ses sources et ses règles : Serveur/Socle/EcransMain/LecturePiecesDossier.cs.

/// <summary>L'adresse de la lecture : GET, les pièces du dossier RCS qui porte un numéro de gestion (<see cref="PiecesDemandees"/>). Le
/// fichier d'une édition se lit au clic, par RoutesEcransGeneres.DocumentEdition.</summary>
public static class RoutesPiecesDossier
{
    public const string Pieces = "/ecrans-main/{greffe}/dossiers/{numero}/pieces";

    public static string Pour(string greffe, string numero)
        => RoutesEcransMain.Pour(Pieces, greffe).Replace("{numero}", Uri.EscapeDataString(numero), StringComparison.Ordinal);
}

/// <summary>La réponse : <paramref name="Rubriques"/> null = aucun dossier RCS de ce greffe ne porte ce numéro.</summary>
public sealed record PiecesDemandees(ElementLu[]? Rubriques);

/// <summary>Un élément de l'arbre : une rubrique, un dépôt, une formalité… (<paramref name="Document"/> null), ou une pièce.</summary>
/// <param name="Cle">Son identité dans la base (« acte-1932529 ») : la même d'une lecture à l'autre, quoi que devienne son libellé.</param>
/// <param name="Date">Celle que RIG v2 montre ; pour une pièce qui n'en a pas, celle du dépôt ou de la formalité qui la range.</param>
/// <param name="Origine">Ce qui la situe : « Dépôt n°A2025/008570 du 10/07/2025 », « Édition pour PROJURISTE ».</param>
public sealed record ElementLu(string Cle, string Libelle, DateTime? Date, string Origine, DocumentLu? Document, ElementLu[] Elements);

/// <summary>Le document d'une pièce : où il est, sans le lire.</summary>
/// <param name="Extension">« pdf », « doc » ; vide quand il n'y a pas de fichier.</param>
/// <param name="Edition">L'édition dont le serveur rend le fichier (<see cref="EtatDocument.Base"/>).</param>
/// <param name="Adresse">La page qui le publie (<see cref="EtatDocument.Web"/>).</param>
/// <param name="Numerisee">Le GUID d'une pièce numérisée par RIG v2 : son fichier se lit dans la GED de RIG V3 par
/// RoutesEcransGeneres.DocumentNumerisee quand il y a été repris (<see cref="EtatDocument.Base"/>).</param>
public sealed record DocumentLu(EtatDocument Etat, string Extension = "", int? Pages = null, int? Edition = null, string? Adresse = null,
                                Guid? Numerisee = null)
{
    /// <summary>Son dépôt est confidentiel, ou la pièce n'est pas diffusable : l'agent le confirme avant de l'envoyer par mail, comme dans RIG v2.</summary>
    public bool Confidentiel { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<EtatDocument>))]
public enum EtatDocument
{
    /// <summary>Son fichier est dans la base du greffe : il s'ouvre.</summary>
    Base,
    /// <summary>Numérisé ou archivé par RIG v2 dans sa GED (VidiGED), et pas encore repris dans la GED de RIG V3 : il ne s'ouvre pas.</summary>
    VidiGed,
    /// <summary>Pas encore numérisé.</summary>
    NonNumerise,
    /// <summary>RIG v2 le dit non numérisable : il n'aura jamais de document.</summary>
    NonNumerisable,
    /// <summary>La base annonce un fichier qu'elle n'a pas.</summary>
    Absent,
    /// <summary>Publié sur un site : l'annonce du BODACC.</summary>
    Web,
}
