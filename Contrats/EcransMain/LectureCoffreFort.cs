namespace RigV3.Contrats.EcransMain;

// « Coffre-fort » (PROC_COFFRE_FORT, web/src/ecrans/EcranCoffreFort.tsx), écran fait main lu dans la base du greffe (plan
// « RIG v3 100 % fonctionnel », lot 20, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureCoffreFort.cs.

/// <summary>L'adresse de la lecture : GET, l'historique des dépôts au coffre-fort (<see cref="DepotsCoffreLus"/>).</summary>
public static class RoutesCoffreFort
{
    public const string Depots = "/ecrans-main/{greffe}/coffre-fort";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type Agir, Nom <see cref="Retransmettre"/>, Ids = les dépôts
    /// cochés, CFEC_ID_CFEC) : le bouton « Re-transmettre » de RIG v2 (FORM_COFFRE_FORT.cs:30, :76-80 ; OPE_TREEVIEW_RETRANSMETTRE.reTransmettre).
    /// Rend un <c>ResultatGeste</c> (422 : le refus de RIG v2). L'écriture : Serveur/Socle/EcransMain/EcritureCoffreFort.cs (plan « RIG v3
    /// complet, mesuré par le banc du parcours complet », lot 10).
    /// </summary>
    public const string Retransmission = "/ecrans-main/{greffe}/coffre-fort/retransmettre";

    /// <summary>Le nom du geste : le libellé du bouton de RIG v2 (FORM_COFFRE_FORT.cs:30).</summary>
    public const string Retransmettre = "Re-transmettre";

    /// <summary>GET la liste « À transmettre » (<see cref="DepotsATransmettre"/>) : « ?du=aaaa-mm-jj&amp;au=aaaa-mm-jj », les deux facultatifs. POST le geste <see cref="Transmettre"/> (Type Agir, Ids = les
    /// <see cref="DepotATransmettre.Cle"/> cochées). Serveur/Socle/EcransMain/TransmissionCoffreFort.cs (lot 20 du plan-30d57fd7).</summary>
    public const string ATransmettre = "/ecrans-main/{greffe}/coffre-fort/a-transmettre";

    /// <summary>Le nom du geste : le libellé du bouton de RIG v2 (FORM_COFFRE_FORT).</summary>
    public const string Transmettre = "Transmettre";
}

/// <summary>Un document du greffe que quelqu'un attend dans son coffre-fort : sa <paramref name="Cle"/> (« pièce|numéro|type de destinataire|numéro du destinataire »), l'affaire, la nature et ce qui la
/// porte (l'évènement ou la décision), son jour, le destinataire ; <paramref name="Erreur"/> non vide : il ne peut pas partir, et pourquoi.</summary>
public sealed record DepotATransmettre(string Cle, string Numero, string Affaire, string Nature, string LibelleNature, string Objet, DateTime Jour, string TypeDestinataire, string NomDestinataire, string Coffre, string Erreur);

/// <summary>Les documents à transmettre du <paramref name="Du"/> au <paramref name="Au"/> (au plus le plafond) et leur total ; <paramref name="Du"/> null : aucune transmission n'a jamais eu lieu, la date est à dire.</summary>
public sealed record DepotsATransmettre(DepotATransmettre[] Lignes, int Total, DateTime? Du, DateTime Au);

/// <summary>
/// Un dépôt au coffre-fort électronique (DEMAT_CFEC de RIG v2), aux colonnes de l'historique (OPE_RESULTAT_HISTORIQUE) : son
/// identifiant, l'entité (numéro d'instance), la nature du document, le destinataire (type, abrégé et nom du mandataire),
/// l'état (code et libellé de DEMAT_ETAT, ou l'erreur), le nom du document dans le coffre, l'identifiant du dépôt et les dates
/// du suivi.
/// </summary>
public sealed record DepotCoffreLu(int Id, string Entite, string TypeEntite, string Nature, string TypeDestinataire, string AbregeDestinataire,
                                   string NomDestinataire, string Etat, string LibelleEtat, string Erreur, string NomDocument,
                                   string IdentifiantDepot, DateTime? TraitementRig, DateTime? ReceptionAr, DateTime? Depot,
                                   DateTime? AccuseReception, DateTime? Lecture)
{
    /// <summary>Le nom du coffre du destinataire ; vide : on ne le connaît pas.</summary>
    public string Coffre { get; init; } = "";

    /// <summary>Ses envois, du plus récent au plus ancien (base commune, edi.FluxSortant).</summary>
    public EnvoiDepotCoffre[] Envois { get; init; } = [];
}

/// <summary>Un envoi du dépôt : le jour où la V3 l'a préparé, le fichier qui le porte et son départ (null : pas encore parti), l'erreur de sa préparation.</summary>
public sealed record EnvoiDepotCoffre(DateTime PrepareLe, string Fichier, DateTime? PartiLe, string Erreur);

/// <summary>Les dépôts lus (au plus le plafond), du plus récent au plus ancien, et leur total.</summary>
public sealed record DepotsCoffreLus(DepotCoffreLu[] Lignes, int Total);
