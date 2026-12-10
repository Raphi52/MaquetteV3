namespace RigV3.Contrats.EcransMain;

// « Paramètres » (PROC_PARAMETRES, web/src/ecrans/EcranParametres.tsx), écran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue
// settings » pour y choisir son scanner, ceux qui ne marcheront pas en rouge avec la raison). Le lecteur :
// Serveur/Socle/EcransMain/LectureScanners.cs ; le pont : Pont/EcranParametres.cs.

/// <summary>Les adresses de l'écran « Paramètres ».</summary>
public static class RoutesScanners
{
    /// <summary>GET : les scanners déclarés pour le greffe, et celui de la fiche RIG v2 de l'agent (<see cref="ScannersGreffeLus"/>).</summary>
    public const string Scanners = "/ecrans-main/{greffe}/scanners";

    /// <summary>POST <see cref="ChoixScanner"/> : le scanner choisi, écrit dans la fiche RIG v2 de l'agent (<see cref="ScannerDefautV2"/>).</summary>
    public const string ScannerDefaut = "/ecrans-main/{greffe}/scanners/defaut";

    /// <summary>
    /// POST <see cref="ActivationScanner"/> : ACTIVE un scanner du greffe (SCANR_ENABLED = 1), dans RIG v2 et dans la copie de la V3
    /// (<see cref="ScannerActive"/>) ; réservé aux agents d'Amitel, comme « Gestion des scanners » de RIG v2 (10/12/2026).
    /// </summary>
    public const string Activer = "/ecrans-main/{greffe}/scanners/activer";

    /// <summary>
    /// POST <see cref="DeclarationImprimante"/> : DÉCLARE une imprimante dans les imprimantes d'édition du greffe (IMPRIMANTE_EDITION,
    /// nom logique = nom physique = sa file Windows), dans RIG v2 et dans la copie de la V3 (<see cref="ImprimanteDeclaree"/>) ;
    /// réservé aux agents d'Amitel, comme la console « Gestion des imprimantes » de RIG v2 (10/12/2026).
    /// </summary>
    public const string DeclarerImprimante = "/ecrans-main/{greffe}/imprimantes/declarer";

    /// <summary>
    /// POST <see cref="DeclarationScanner"/> : DÉCLARE un scanner dans les scanners du greffe (SCANNER, nom et libellé = le nom que son
    /// pilote TWAIN donne, désactivé), dans RIG v2 et dans la copie de la V3 (<see cref="ScannerDeclare"/>) -- ce que la numérisation de
    /// RIG v2 fait au premier scanner qu'elle trouve ; réservé aux agents d'Amitel, comme déclarer une imprimante (10/12/2026).
    /// </summary>
    public const string DeclarerScanner = "/ecrans-main/{greffe}/scanners/declarer";
}

/// <summary>Le scanner à déclarer : le nom que son pilote TWAIN lui donne (« DR-S150 JU410922:172.20.5.27 »).</summary>
public sealed record DeclarationScanner(string Nom);

/// <summary>Le scanner est déclaré dans RIG v2 et dans la V3 (<paramref name="Declare"/>) ; sinon <paramref name="Motif"/> dit pourquoi rien ne l'est.</summary>
public sealed record ScannerDeclare(bool Declare, string? Motif);

/// <summary>L'imprimante à déclarer : le nom de sa file Windows.</summary>
public sealed record DeclarationImprimante(string Nom);

/// <summary>L'imprimante est déclarée dans RIG v2 et dans la V3 (<paramref name="Declaree"/>) ; sinon <paramref name="Motif"/> dit pourquoi rien ne l'est.</summary>
public sealed record ImprimanteDeclaree(bool Declaree, string? Motif);

/// <summary>Le scanner du greffe à activer : son nom de pilote (SCANR_NOM).</summary>
public sealed record ActivationScanner(string Nom);

/// <summary>Le scanner est activé dans RIG v2 et dans la V3 (<paramref name="Active"/>) ; sinon <paramref name="Motif"/> dit pourquoi rien ne l'est.</summary>
public sealed record ScannerActive(bool Active, string? Motif);

/// <summary>Le scanner que l'agent choisit : son nom de pilote (SCANR_NOM), vide pour n'en garder aucun.</summary>
public sealed record ChoixScanner(string Nom);

/// <summary>
/// Ce que RIG v2 a retenu du choix : <paramref name="Ecrit"/> quand UTILISATEUR.UTLST_SCANNER_DEFAUT de l'agent porte le scanner
/// (et UTLST_ID_SCANNER_DEFAUT son numéro dans SCANNER, <paramref name="IdScanner"/>, null s'il n'y est pas) ; sinon
/// <paramref name="Motif"/> dit pourquoi la numérisation de RIG v2 garde l'ancien.
/// </summary>
public sealed record ScannerDefautV2(bool Ecrit, int? IdScanner, string? Motif);

/// <summary>
/// Un scanner de la table SCANNER de RIG v2 : son nom tel que le pilote le donne (SCANR_NOM, « DR-S150 JU410922:172.20.5.27 »),
/// celui que l'écran montre (SCANR_LIBELLE) et s'il est activé pour le greffe (SCANR_ENABLED).
/// </summary>
public sealed record ScannerGreffeLu(string Nom, string Libelle, bool Actif);

/// <summary>
/// Les scanners déclarés pour le greffe, rangés par libellé ; aucun si la base n'a pas la table. <paramref name="ScannerFicheV2"/> :
/// le scanner que la fiche RIG v2 de l'agent qui demande tient déjà (UTILISATEUR.UTLST_SCANNER_DEFAUT), que l'écran montre choisi
/// tant que l'agent n'en a choisi aucun dans la V3 (demande du 10/12/2026) ; null sans valeur, sans compte ou sans base RIG v2.
/// Pour la recherche sur le réseau (10/12/2026) : les IMPRIMANTES du greffe que RIG propose (<paramref name="Imprimantes"/>) et celles
/// qu'il écarte, avec la raison (<paramref name="ImprimantesEcartees"/>) -- la liste du panneau des éditions, pour dire si une
/// imprimante trouvée est connue de RIG --, et si l'agent peut activer un scanner (<paramref name="PeutActiver"/> : agent d'Amitel).
/// </summary>
public sealed record ScannersGreffeLus(ScannerGreffeLu[] Scanners, string? ScannerFicheV2 = null, string[]? Imprimantes = null,
                                       RigV3.Contrats.Socle.ImprimanteEcartee[]? ImprimantesEcartees = null, bool PeutActiver = false);
