using System.Globalization;

namespace RigV3.Contrats.Socle;

// TRA-026 : exporter une liste vers un tableur (lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026).
// Mode d'emploi : docs/reconstruction/transverse-exports.md.

/// <summary>L'adresse de l'export d'une liste en classeur (le greffe dans l'adresse : l'agent y est juge admis).</summary>
public static class RoutesExports
{
    /// <summary>POST <see cref="ListeAExporter"/> : la liste, telle que l'agent la voit, rendue en classeur .xlsx
    /// (<see cref="ClasseurExporte"/>) ; 400 <see cref="RefusGreffe"/> si elle ne s'exporte pas.</summary>
    public const string Classeur = "/socle/greffes/{greffe}/exports/classeur";

    public static string ClasseurPour(string greffe) => Classeur.Replace("{greffe}", Uri.EscapeDataString(greffe));

    /// <summary>Les lignes de donnees qu'une feuille tient au plus : 1 048 576 lignes dans Excel (« Specifications et limites
    /// d'Excel »), moins les trois lignes de tete du classeur de RIG v2 (titre, vide, noms des colonnes) et sa ligne de total.</summary>
    public const int LignesAuPlus = 1_048_576 - 4;

    /// <summary>Les colonnes qu'une feuille tient au plus : 16 384 dans Excel (colonne XFD).</summary>
    public const int ColonnesAuPlus = 16_384;

    /// <summary>Le message de RIG v2 sur une liste vide (OPE_RESULTAT.Exporter, PROC_REQUETES\OPE_RESULTAT.cs:235-238), au mot pres.</summary>
    public const string AucuneDonnee = "Il n'y a aucune donnée à exporter.";

    public const string SansColonne = "La liste n'a aucune colonne : il n'y a rien à exporter.";

    public static string TropDeLignes(int lignes)
        => string.Format(Fr, "La liste a {0:N0} lignes : une feuille de tableur en tient {1:N0} au plus. Filtrez-la avant de l'exporter.", lignes, LignesAuPlus);

    public static string TropDeColonnes(int colonnes)
        => string.Format(Fr, "La liste a {0:N0} colonnes : une feuille de tableur en tient {1:N0} au plus.", colonnes, ColonnesAuPlus);

    /// <summary>Les nombres des messages comme l'agent les lit (« 1 048 572 »), quelle que soit la culture du serveur.</summary>
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static string LigneBoiteuse(int rang, int cellules, int colonnes)
        => $"La ligne {rang} a {cellules} cellule{(cellules > 1 ? "s" : "")} pour {colonnes} colonne{(colonnes > 1 ? "s" : "")} : la liste n'est pas exportée.";
}

/// <summary>Une liste a mettre en classeur, telle que l'ecran la montre.</summary>
/// <param name="Titre">Le titre de la liste (le titre de l'ecran) : en A1 du classeur et dans le nom du fichier.</param>
/// <param name="Colonnes">Les entetes des colonnes montrees, dans leur ordre.</param>
/// <param name="Lignes">Les lignes montrees (apres les filtres de l'agent), chacune avec une cellule par colonne, en texte affiche
/// (« 1 234,50 € », « 18/12/2026 ») ; null ou vide : une cellule vide.</param>
public sealed record ListeAExporter(string Titre, string[] Colonnes, string?[][] Lignes);

/// <summary>Le classeur produit.</summary>
/// <param name="Fichier">Son nom sur le poste : le titre de la liste, « .xlsx ».</param>
/// <param name="Contenu">Les octets du fichier .xlsx.</param>
/// <param name="Lignes">Le nombre de lignes de donnees qu'il porte.</param>
public sealed record ClasseurExporte(string Fichier, byte[] Contenu, int Lignes);
