namespace RigV3.Contrats.Socle;

// LE COURRIER ARRIVE (plan « Reconstruction de RIG — phase 3 », lot 6 : TRA-004 enregistrer un pli et créer ses demandes, TRA-005 rechercher
// une arrivée et éditer le registre des arrivées ; mode d'emploi : docs/reconstruction/transverse-arrivees.md). Le serveur le publie
// (Serveur/Socle/Arrivees/ModuleArrivees.cs) ; l'écran « Arrivée du courrier » l'appelle par son pont (Pont/EcranArriveeBase.cs,
// web/src/ecrans/EcranArrivee.tsx). La recherche reste RoutesEcransMain.Arrivees (LectureArrivees.cs), son contrat RechercheArrivees.
//
// SOURCES V2 (D:\RigApplication\Source\RIG\DLL\Processus\PROC_ARRIVEE) : PROC_ARRIVEE.cs (la demande du processus ARRIVEE, ses éditions,
// _SauverDemandeArrivee), ETP_ARRIVEE.cs (une opération Arrivée et au moins une opération Demande), OPE_ARRIVEE.cs (le pli : mode, date,
// case « A », son affaire), OPE_DEMANDE.cs / OPE_DEMANDE.Designer.cs (chaque demande du pli : type, nom, dossier, numérisation, utilisateur
// désigné, attestation de dépôt) ; la liste des types : Rig_Ult_Metier\COMBO\RCS\ULT_COMBO_CATEGORIE.cs.

/// <summary>Les adresses du courrier arrivé, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis ou sans la fonction).</summary>
public static class RoutesArrivees
{
    /// <summary>GET -> <see cref="ChoixPli"/> : les types de demande saisis à l'arrivée et les agents qu'on peut désigner.</summary>
    public const string Choix = "/socle/greffes/{greffe}/arrivees/choix";

    /// <summary>POST <see cref="PliArrivee"/> -> ResultatGeste (RigV3.Contrats.EcransGeneres) : le pli enregistré, Ids = [numéro d'arrivée,
    /// numéro de la demande d'arrivée, numéros des demandes saisies...] (422 : le refus de RIG v2, rien d'écrit, aucun numéro consommé). TRA-004.</summary>
    public const string Plis = "/socle/greffes/{greffe}/arrivees/plis";

    /// <summary>POST RechercheArrivees (RigV3.Contrats.EcransMain) -> ResultatGeste dont Editions = [le registre produit] : le registre des
    /// arrivées que la recherche trouve, en PDF, par le moteur commun des documents (422 : aucune arrivée, rien d'écrit). TRA-005.</summary>
    public const string Registre = "/socle/greffes/{greffe}/arrivees/registre";

    /// <summary>La fonction de RIG v2 qui ouvre la saisie des arrivées (FONCTION « ARRIVEE », « Saisie des arrivées », type DLL) : exigée
    /// par chaque route.</summary>
    public const string Fonction = "ARRIVEE";

    /// <summary>Les demandes d'un pli au plus (proc_arrivee.md : une OPE_ARRIVEE puis jusqu'à 99 OPE_DEMANDE).</summary>
    public const int DemandesAuPlus = 99;

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);
}

/// <summary>
/// Une demande saisie sous le pli (OPE_DEMANDE) : son type (<see cref="TypeDemande"/> = la référence du type, CTGR_REFERENCE), son nom
/// (« Nom de la demande », obligatoire), le dossier RCS (« N° dossier / siren / liasse » : un numéro de gestion ; facultatif), la case
/// « Numérisation » et son « Utilisateur désigné » (identifiant RIG v2 de l'agent), la case « Attestation de dépôt ».
/// </summary>
public sealed record DemandeDuPli(string TypeDemande, string Nom, string? Dossier, bool Numerisation, int? UtilisateurDesigne, bool AttestationDepot);

/// <summary>Un pli arrivé : son mode (vide : PTT, comme RIG v2), sa date (vide : aujourd'hui) et ses demandes (1 à
/// <see cref="RoutesArrivees.DemandesAuPlus"/>).</summary>
public sealed record PliArrivee(string? Mode, DateOnly? Date, DemandeDuPli[] Demandes);

/// <summary>Un type de demande offert à l'arrivée : sa référence, son nom (CTGR_NOM, ce que la liste de RIG v2 montre) et si la case
/// « Numérisation » lui est ouverte.</summary>
public sealed record TypeDemandePli(string Reference, string Nom, bool Numerisation);

/// <summary>Un agent qu'on peut désigner pour la numérisation : son identifiant RIG v2 et son nom.</summary>
public sealed record AgentDesignable(int IdV2, string Nom);

/// <summary>Ce que la saisie d'un pli propose.</summary>
public sealed record ChoixPli(TypeDemandePli[] Types, AgentDesignable[] Agents);
