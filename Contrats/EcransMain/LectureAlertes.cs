namespace RigV3.Contrats.EcransMain;

// Les comptes de l'accueil (« 182 dossiers attendent », la liste par famille, les pastilles de la barre du bas), lus dans la base du
// greffe de la session (plan-000b8029, 17/12/2026). Le lecteur : Serveur/Socle/EcransMain/LectureAlertes.cs.

/// <summary>L'adresse de la lecture : GET, le compte de chaque alerte du greffe (<see cref="AlertesLues"/>).</summary>
public static class RoutesAlertes
{
    public const string Alertes = "/ecrans-main/{greffe}/alertes";
}

/// <summary>Le compte d'une alerte.</summary>
/// <param name="Code">Son code RIG v2 (DESCRIPTION_ALERTE.DESCALRT_ID), celui de CatalogueAlertes.Types.</param>
/// <param name="Nombre">Combien de dossiers attendent ; null : sa requête a échoué ou n'a pas fini à temps, les autres comptes restent justes.</param>
public sealed record CompteAlerte(int Code, int? Nombre);

/// <summary>Les comptes des alertes que CE greffe montre. Une alerte absente n'a pas de compte ici : RIG v2 ne la montre pas dans ce
/// greffe, ou la base V3 n'a pas de quoi la compter.</summary>
public sealed record AlertesLues(CompteAlerte[] Comptes)
{
    /// <summary>Quand le serveur les a comptés (UTC) : par son calcul de fond, ou à la demande d'un accueil (EXP-013,
    /// Serveur/Socle/Accueil/CalculAlertesGreffes.cs) ; null d'un serveur qui ne le dit pas.</summary>
    public DateTime? CalculesLe { get; init; }
}
