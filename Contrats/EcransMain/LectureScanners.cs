namespace RigV3.Contrats.EcransMain;

// « Paramètres » (PROC_PARAMETRES, web/src/ecrans/EcranParametres.tsx), écran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue
// settings » pour y choisir son scanner, ceux qui ne marcheront pas en rouge avec la raison). Le lecteur :
// Serveur/Socle/EcransMain/LectureScanners.cs ; le pont : Pont/EcranParametres.cs.

/// <summary>L'adresse de la lecture : GET, les scanners déclarés pour le greffe (<see cref="ScannersGreffeLus"/>).</summary>
public static class RoutesScanners
{
    public const string Scanners = "/ecrans-main/{greffe}/scanners";
}

/// <summary>
/// Un scanner de la table SCANNER de RIG v2 : son nom tel que le pilote le donne (SCANR_NOM, « DR-S150 JU410922:172.20.5.27 »),
/// celui que l'écran montre (SCANR_LIBELLE) et s'il est activé pour le greffe (SCANR_ENABLED).
/// </summary>
public sealed record ScannerGreffeLu(string Nom, string Libelle, bool Actif);

/// <summary>Les scanners déclarés pour le greffe, rangés par libellé ; aucun si la base n'a pas la table.</summary>
public sealed record ScannersGreffeLus(ScannerGreffeLu[] Scanners);
