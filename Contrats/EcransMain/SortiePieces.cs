using System.Text.RegularExpressions;

namespace RigV3.Contrats.EcransMain;

// IMPRIMER ET ENVOYER PAR MAIL LES PIÈCES D'UN DOSSIER DU GREFFE, depuis sa page (24/12/2026, conv-3132). RIG v2 le fait depuis son arbre (PROC_VDOSSIER :
// Nodes\Document.cs Print, Nodes\Folder.cs Print, ETP_VGED\OPE_VGED.cs _EnvoiMail) ; le serveur, ses règles et ses écarts nommés :
// Serveur/Socle/EcransMain/SortiePieces.cs.

/// <summary>Les adresses, dans la base V3 du greffe <c>{greffe}</c>. 403 : agent non admis, inconnu de la base du greffe, ou sans la fonction de RIG v2.</summary>
public static class RoutesSortiePieces
{
    /// <summary>GET, <c>?affaire=true</c> pour une affaire du tribunal : <see cref="ChoixSortiePieces"/>.</summary>
    public const string Choix = "/ecrans-main/{greffe}/pieces/sortie";
    /// <summary>POST <see cref="ImpressionPieces"/> : ResultatGeste (RigV3.Contrats.EcransGeneres). 422 : refusé, rien d'écrit ni d'imprimé.</summary>
    public const string Imprimer = "/ecrans-main/{greffe}/pieces/imprimer";
    /// <summary>POST <see cref="EnvoiPieces"/> : ResultatGeste. 422 : refusé, rien d'écrit ni d'envoyé.</summary>
    public const string Envoyer = "/ecrans-main/{greffe}/pieces/envoyer";

    /// <summary>Les fonctions de RIG v2 dont l'écran montre ces pièces : le dossier RCS (VGED, que l'écran reprend dès qu'elle pointe sur PROC_VDOSSIER.dll,
    /// FORM_VGED.cs:107 ; dans RIG_DEV les agents n'ont qu'elle, aucun rôle ne porte VDOSSIER), l'affaire du tribunal (PROC_VJUD.Designer.cs:84).</summary>
    public const string FonctionDossier = "VGED", FonctionAffaire = "VJUD";

    public static string FonctionPour(bool affaire) => affaire ? FonctionAffaire : FonctionDossier;
}

/// <summary>Ce que l'agent peut choisir : les imprimantes du greffe (leur nom logique, sans celles réservées à Amitel pour un autre agent), et les modèles
/// de courriel.</summary>
public sealed record ChoixSortiePieces(string[] Imprimantes, ModeleCourrielPiece[] Modeles)
{
    /// <summary>Ce serveur n'imprime pas pour de vrai (réglage « Impression:Mode ») : chaque impression est un fichier PDF, aucune feuille ne sort.</summary>
    public bool ImpressionSimulee { get; init; }
}

/// <summary>Un modèle de courriel du greffe, son texte à lire. <paramref name="Html"/> : il est mis en forme, l'agent ne le change pas.</summary>
public sealed record ModeleCourrielPiece(string Type, string Libelle, string Sujet, string Corps, bool Html);

/// <summary>Une pièce à sortir : son libellé dans l'arbre, et où est son fichier (DocumentLu) -- une édition, ou une pièce numérisée.</summary>
public sealed record PieceASortir(string Libelle, int? Edition = null, Guid? Numerisee = null);

/// <param name="Objet">Ce que l'agent a choisi et son dossier (« Statuts mis à jour (2022B00004) ») : le nom de la demande.</param>
/// <param name="Affaire">Une affaire du tribunal, et non un dossier RCS : la fonction demandée à l'agent.</param>
public sealed record ImpressionPieces(string Objet, PieceASortir[] Pieces, string Imprimante, int Exemplaires = 1, bool Affaire = false);

/// <param name="Destinataires">Une ou plusieurs adresses, séparées par des points-virgules : un courriel chacune, comme RIG v2.</param>
/// <param name="Sujet">Vide : celui du modèle.</param>
/// <param name="Corps">Vide : celui du modèle.</param>
/// <param name="Numero">Le numéro du dossier et <paramref name="Nom"/>, le sien : ce que les variables d'un modèle nomment (<see cref="VariablesCourriel"/>).</param>
public sealed record EnvoiPieces(string Objet, PieceASortir[] Pieces, string Destinataires, string Modele, string Sujet = "", string Corps = "", bool Affaire = false,
                                 string Numero = "", string Nom = "");

/// <summary>LES VARIABLES D'UN MODÈLE DE COURRIEL (« $$NomAffaireJud »), remplies à l'envoi comme RIG v2 (DemandeEdition.RemplirTagsModeleEmail) : le numéro et le nom de
/// l'affaire, le libellé du document. Celle qui n'a pas de valeur ici est retirée, comme là-bas : elle ne part jamais telle quelle chez le destinataire.</summary>
public static partial class VariablesCourriel
{
    [GeneratedRegex(@"\$\$(?<nom>[-\w]+(?:\.[-\w]+)*)", RegexOptions.CultureInvariant)]
    private static partial Regex Variable();

    public static string Remplir(string texte, string numero, string nom, IEnumerable<string> documents)
        => Variable().Replace(texte, m => m.Groups["nom"].Value.ToLowerInvariant() switch
        {
            "numeroaffairejud" or "entitemere.numerorole" => numero,
            "nomaffairejud" or "entitemere.nomdemande" => nom,
            "numeroetnomaffairejud" or "entitemere.titretablot2" => $"{numero} {nom}".Trim(),
            "libelledocument" or "dmned_libelle_document" => string.Join(", ", documents),
            // Le nom que la procédure collective et l'instance portent elles-mêmes.
            var v when v.EndsWith(".prcll_nom_affaire", StringComparison.Ordinal) || v.EndsWith(".instn_nom_courant", StringComparison.Ordinal) => nom,
            _ => "",
        });
}
