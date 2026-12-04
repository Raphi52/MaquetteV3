namespace RigV3.Contrats.EcransMain;

// « Contrôle des scans » (PROC_CONTROLE_VIDIGED, web/src/ecrans/EcranControleVidiged.tsx), écran fait main lu et écrit dans les tables
// communes de la base du greffe (commun.CONTROLE_VIDIGED, commun.CONTROLE_VIDIGED_EN_COURS : Base/migrations/REC-001_base-commune.sql).
// Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026). Lecture : Serveur/Socle/EcransMain/LectureControleVidiged.cs ; geste :
// Serveur/Socle/EcransMain/EcritureControleVidiged.cs.

/// <summary>Les adresses de l'écran du contrôle des scans.</summary>
public static class RoutesControleVidiged
{
    /// <summary>POST <see cref="CriteresControleVidiged"/> : « Actualiser » de RIG v2 (<see cref="ControlesVidigedLus"/>).</summary>
    public const string Controles = "/ecrans-main/{greffe}/controle-vidiged";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type Agir, Nom <see cref="ReprendreDeZero"/>) : la part de
    /// « Traiter » → « Reprendre de zéro » de RIG v2 qui écrit dans les tables reprises (OPE_RESULTATS.cs, Relancer :361-373,
    /// CleanControleVidiged :375-388). Valeurs : <see cref="ChampsControleVidiged"/>. Rend un <c>ResultatGeste</c> ; 422 : le refus.
    /// </summary>
    public const string Gestes = "/ecrans-main/{greffe}/controle-vidiged/gestes";

    /// <summary>Le nom du geste : le choix [No] du dialogue de « Traiter » (OPE_CRITERES.cs:199).</summary>
    public const string ReprendreDeZero = "Reprendre de zéro";
}

/// <summary>Les clés des valeurs du geste : les critères de RIG v2 (OPE_CRITERES.cs, GetCritere :221-235).</summary>
public static class ChampsControleVidiged
{
    /// <summary>Les greffes cochés (ult_cbchRig), séparés par « , ».</summary>
    public const string Greffes = "Greffes";
    /// <summary>Les bases VidiGED cochées (ult_cbchType), séparées par « , ».</summary>
    public const string Bases = "Bases";
    /// <summary>« Obsolète uniquement » (ult_chkObsolete) : True ou False.</summary>
    public const string ObsoleteUniquement = "Obsolète uniquement";
}

/// <summary>
/// Les critères de « Actualiser » (OPE_CRITERES.cs, GetCritere :221-235). <paramref name="Greffes"/> vide : le greffe de la base ;
/// <paramref name="Bases"/> vide : les quatre bases que RIG v2 propose (OPE_CRITERES.cs:51-56). <paramref name="Plafond"/> : « Top »
/// (10 000 à l'ouverture, :36), la taille d'une page. <paramref name="Depuis"/> : la date d'archivage minimale d'une ligne affichée.
/// </summary>
public sealed record CriteresControleVidiged(string[] Greffes, string[] Bases, bool ObsoleteUniquement = false, int Plafond = 10000,
                                             DateTime? Depuis = null, int Page = 1);

/// <summary>Une ligne de la grille de RIG v2 (OPE_RESULTATS.cs:40-48, :93-104) : rang, dates, base, guid, CD, info et taille.</summary>
public sealed record ControleVidigedLu(int Id, int Rang, Guid Guid, string Greffe, string Base, string Cd, int IdCd, DateTime Date,
                                       DateTime? DateArchivage, int TailleOctets, string Info);

/// <summary>Un traitement en cours (CONTROLE_VIDIGED_EN_COURS) : où « Poursuivre » reprendrait dans la base VidiGED.</summary>
public sealed record ControleEnCoursLu(int Id, Guid GuidBase, string Greffe, string Base, int? IdDernierTraitement, string Info);

/// <summary>
/// Ce que « Actualiser » montre : la page <paramref name="Lignes"/>, le total filtré (<paramref name="Total"/>, le badge « n / total
/// résultats »), la somme des tailles (le résumé), les traitements en cours des greffes choisis, les greffes présents dans la table et
/// les bases proposées. <paramref name="GreffeV2"/> : le greffe de la base (commun.Reprise ; null : jamais reprise).
/// </summary>
public sealed record ControlesVidigedLus(string? GreffeV2, string[] GreffesChoisis, string[] BasesChoisies, ControleVidigedLu[] Lignes, int Total,
                                         int Pages, long SommeOctets, ControleEnCoursLu[] EnCours, string[] GreffesConnus, string[] Bases);
