namespace RigV3.Serveur.Import;

/// <summary>
/// LES TABLES NEUVES LIVREES AVANT LA REGLE DES IDENTIFIANTS AUTOMATIQUES (lots 5 et 6 du plan-ed72ac5b) : leur cle Id n'est pas une colonne
/// IDENTITY (RCS-001, PCOL-001). Le lot 16 la leur donne en les mettant au modele cible, et vide cette liste. Aucune autre table n'y entre
/// (banc tests/ModeleV3Check) : une table neuve sans identifiant automatique est refusee a l'import (<see cref="MoteurImport"/>) et a
/// l'ecriture d'un ecran (EcrivainEcran.InsererAsync). En attendant, ces treize-la gardent « MAX + 1 », qui redonne le numero d'une ligne supprimee.
/// </summary>
public static class TablesEnAttente
{
    public static readonly IReadOnlySet<string> SansIdentite = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "rcs.GestionDiligence", "rcs.ParametreGestionDiligence", "rcs.GroupeDiligence", "rcs.ParametreGroupeDiligence", "rcs.ParametreNatureDiligence",
        "rcs.IndicateurNatureDiligence", "rcs.ParametreDiligence", "rcs.Diligence", "rcs.Relance", "rcs.DiligenceExclue",
        "pcol.Audience", "pcol.AudienceSupprimee", "pcol.AppelAffaire",
    };
}
