namespace RigV3.Contrats.Jarvitel;

/// <summary>
/// LES MAINS DE JARVITEL PAR LE SERVEUR (plan-9741df71, lot 4, decisions 3, 4 et 5 ; mode d'emploi : docs/jarvitel-mains.md,
/// « Les mains passent par le serveur »). Autowin n'atteint jamais l'application de l'agent : Outils/Jarvitel/rig.mjs appelle le
/// serveur RIG V3 avec la cle du relais et le fil de l'echange ; le serveur remet l'appel d'outil a l'application qui a ouvert
/// CET echange (son agent, son greffe, sa session), qui le joue avec le coeur de ses mains (Pont/PorteJarvitel.cs) et rend le
/// resultat. L'application est abonnee par une connexion SORTANTE (attente longue) : rien n'ecoute sur le poste de l'agent.
///
/// Deux familles d'adresses :
///  - celles de rig.mjs portent la cle du relais (<see cref="RoutesBoiteJarvitel.EnTeteCle"/>) et le fil de l'echange ; le serveur
///    ne transmet qu'a l'application de cet echange, jamais a une autre ;
///  - celles de l'APPLICATION portent <c>{greffe}</c> et la politique AgentAdmis : l'agent est celui de la session Windows, il
///    ne recoit que les appels des echanges de son compte, dans ce greffe, ouverts par sa session.
/// Les appels vivent en memoire du serveur (decision 6) : l'application doit etre ouverte.
/// </summary>
public static class RoutesMainsJarvitel
{
    // ---- rig.mjs (cle du relais) ----------------------------------------------------------------------------------

    /// <summary>GET : le catalogue des outils de l'application de l'echange.</summary>
    public const string Outils = "/jarvitel/mains/{fil}/outils";

    /// <summary>POST, corps = les parametres (objet JSON) : un outil de lecture.</summary>
    public const string Lire = "/jarvitel/mains/{fil}/lire/{outil}";

    /// <summary>POST, corps = les parametres : un outil d'ecriture, prepare et mis en attente de l'agent (202).</summary>
    public const string Agir = "/jarvitel/mains/{fil}/agir/{outil}";

    /// <summary>GET : l'etat d'une demande d'ecriture de cet echange (rig.mjs « attendre »).</summary>
    public const string Demande = "/jarvitel/mains/{fil}/demandes/{demande}";

    // ---- L'application (AgentAdmis) -------------------------------------------------------------------------------

    /// <summary>GET « ?session=…&amp;attente=s » : les appels d'outils a jouer (<see cref="AppelMainsJarvitel"/>[]), attendus
    /// jusqu'a <see cref="RoutesBoiteJarvitel.AttenteAuPlus"/> s, sinon liste vide. Tant qu'elle y revient, l'application est
    /// abonnee : ses echanges la joignent.</summary>
    public const string Appels = "/socle/{greffe}/mains-jarvitel/appels";

    /// <summary>POST <see cref="ResultatMainsJarvitel"/> : le resultat d'un appel remis a CETTE application (meme agent, meme greffe,
    /// meme session) ; 404 sinon.</summary>
    public const string Resultat = "/socle/{greffe}/mains-jarvitel/appels/{appel}/resultat";

    /// <summary>POST <see cref="FinMainsJarvitel"/> : l'application se ferme ; ses appels en cours echouent aussitot
    /// (« application fermée »).</summary>
    public const string Fin = "/socle/{greffe}/mains-jarvitel/fin";

    // ---- Les bornes ----------------------------------------------------------------------------------------------

    /// <summary>Le reglage du serveur : le plus long qu'un appel attend le resultat de l'application, en secondes
    /// (<see cref="DelaiParDefautS"/> sans lui).</summary>
    public const string ReglageDelai = "Jarvitel:DelaiMains";

    /// <summary>Le delai d'un appel sans reglage : 2 minutes (un outil lit le serveur et rend ; la decision de l'agent, elle, se
    /// lit par des appels « demande » successifs).</summary>
    public const int DelaiParDefautS = 120;

    /// <summary>Une application qui n'est revenue chercher ses appels depuis ce delai est fermee (plantage, poste coupe).</summary>
    public static readonly TimeSpan AbsenceAuPlus = TimeSpan.FromSeconds(30);

    /// <summary>Les plus gros parametres d'un outil (octets).</summary>
    public const int ParametresAuPlus = 1024 * 1024;

    /// <summary>Le plus gros resultat rendu par l'application (signes du JSON).</summary>
    public const int ResultatAuPlus = 8 * 1024 * 1024;

    public static string OutilsPour(string fil) => Outils.Replace("{fil}", Uri.EscapeDataString(fil));

    public static string LirePour(string fil, string outil)
        => Lire.Replace("{fil}", Uri.EscapeDataString(fil)).Replace("{outil}", Uri.EscapeDataString(outil));

    public static string AgirPour(string fil, string outil)
        => Agir.Replace("{fil}", Uri.EscapeDataString(fil)).Replace("{outil}", Uri.EscapeDataString(outil));

    public static string DemandePour(string fil, string demande)
        => Demande.Replace("{fil}", Uri.EscapeDataString(fil)).Replace("{demande}", Uri.EscapeDataString(demande));

    public static string AppelsPour(string greffe, string session, int? attente = null)
        => Appels.Replace("{greffe}", Uri.EscapeDataString(greffe)) + "?session=" + Uri.EscapeDataString(session)
           + (attente is { } s ? "&attente=" + s.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");

    public static string ResultatPour(string greffe, string appel)
        => Resultat.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{appel}", Uri.EscapeDataString(appel));

    public static string FinPour(string greffe) => Fin.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Ce que rig.mjs peut demander a l'application : les quatre commandes de ses quatre routes, et rien d'autre.</summary>
public static class CommandesMainsJarvitel
{
    public const string Outils = "outils";
    public const string Lire = "lire";
    public const string Agir = "agir";
    public const string Demande = "demande";
}

/// <summary>Les motifs des refus du SERVEUR (ceux de l'application passent tels quels) : rig.mjs en tire son code de sortie.</summary>
public static class MotifsMainsJarvitel
{
    /// <summary>400 : le fil de l'adresse n'est pas « conv- » et 1 a 12 chiffres.</summary>
    public const string Fil = "fil";

    /// <summary>404 : aucun echange n'a ce fil.</summary>
    public const string EchangeInconnu = "echange-inconnu";

    /// <summary>503 : l'application qui a ouvert l'echange n'est pas abonnee (fermee, ou jamais ouverte).</summary>
    public const string ApplicationFermee = "application-fermee";

    /// <summary>504 : l'application a recu l'appel mais n'a pas rendu de resultat dans le delai.</summary>
    public const string Delai = "delai";
}

/// <summary>Un appel d'outil remis a l'application.</summary>
/// <param name="Appel">Son identifiant, a rappeler avec le resultat.</param>
/// <param name="Commande">Une de <see cref="CommandesMainsJarvitel"/>.</param>
/// <param name="Nom">L'outil (lire, agir) ou la demande (demande) ; null pour outils.</param>
/// <param name="Parametres">Les parametres de l'outil, en JSON tel que rig.mjs les a envoyes ; null sans corps.</param>
/// <param name="Fil">Le fil Autowin de l'echange qui agit : les appels au serveur de l'outil le portent (« par Jarvitel »).</param>
public sealed record AppelMainsJarvitel(string Appel, string Commande, string? Nom, string? Parametres, string Fil);

/// <summary>Le resultat d'un appel, rendu par l'application.</summary>
/// <param name="Session">La session de l'application (celle de son abonnement).</param>
/// <param name="Code">Le statut HTTP que rig.mjs recevra (200, 202, 400, 404, 500).</param>
/// <param name="Corps">Le corps JSON que rig.mjs recevra, tel quel.</param>
public sealed record ResultatMainsJarvitel(string Session, int Code, string Corps);

/// <summary>Le resultat est arrive au serveur ; <paramref name="Attendu"/> faux : rig.mjs n'attendait plus (delai passe).</summary>
public sealed record ResultatMainsJarvitelRecu(bool Attendu);

/// <summary>L'application <paramref name="Session"/> se ferme.</summary>
public sealed record FinMainsJarvitel(string Session);
