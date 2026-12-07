using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Clients en compte » (PROC_GCLIENT, menu Expresso CLIGESTION) : AJOUTER un client en compte (« Nouveau » de la liste,
/// frmListeClients.frm cmdNouveau_Click) et MODIFIER celui qu'on ouvre (double-clic, lvwListeClients_DblClick ; la fiche frmClient.frm,
/// cmdValider). Lot 21 du plan-0b5d53ce (05/12/2026).
/// L'écriture est celle de la fiche client partagée (Serveur/Socle/EcransMain/EcritureClients.cs) : mêmes tables rec.Client et
/// v2.CLIENT_SOLDE, même demande GCLIENT, même trace « client ». Ce fichier ne recopie aucune règle. Il fait deux choses :
///   1. il reçoit les champs hors colonnes sous leur clé « Section › champ » (le descripteur ExpressoClients.cs les range en sections) ;
///   2. il rend chaque champ fautif sur la clé que l'écran affiche, pour qu'il passe en rouge : la clé nue pour une colonne,
///      « Section › champ » pour un champ de section (ClesDeFiche).
/// NON REPRIS (nommés, lot 21, à faire) : la suppression (frmListeClients.frm:566, cmdSupprimer) ; les adresses et les contacts de la
/// fiche (frmClient.frm, lvwAdresse, lvwContacts) ; le compte PC et prévention (chkCptePC, frmClient.frm:1616) ; la proposition d'un numéro
/// de compte (cmdCompleteCompte, :2006) ; le mot de passe web (cmdGenereMdP, :2086 ; cmdGenrereMdps de la liste, frmListeClients.frm:709) ;
/// le mode par lot, que le socle n'offre pas aux Référentiels.
/// TRACE : famille « client », « a cree » / « a modifie » (EcritureClients).
/// </summary>
internal sealed class EcrivainClientsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GCLIENT";
    public string Ecran => "Clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier];

    /// <summary>Les champs hors colonnes, par leur libellé nu (la clé de EcritureClients) vers leur clé d'écran (« Section › libellé »).
    /// Les sections sont celles de ExpressoClients.cs : Identité, Communication, Paramétrage, Informations.</summary>
    internal static readonly IReadOnlyDictionary<string, string> ClesDeFiche = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [RoutesClients.ChampPrenom] = GesteEcran.Cle("Identité", RoutesClients.ChampPrenom),
        [RoutesClients.ChampSiren] = GesteEcran.Cle("Identité", RoutesClients.ChampSiren),
        [RoutesClients.ChampMail] = GesteEcran.Cle("Communication", RoutesClients.ChampMail),
        [RoutesClients.ChampTelephone] = GesteEcran.Cle("Communication", RoutesClients.ChampTelephone),
        [RoutesClients.ChampPortable] = GesteEcran.Cle("Communication", RoutesClients.ChampPortable),
        [RoutesClients.ChampModePaiement] = GesteEcran.Cle("Paramétrage", RoutesClients.ChampModePaiement),
        [RoutesClients.ChampProvision] = GesteEcran.Cle("Paramétrage", RoutesClients.ChampProvision),
        [RoutesClients.ChampReleveFacture] = GesteEcran.Cle("Paramétrage", RoutesClients.ChampReleveFacture),
        [RoutesClients.ChampNotes] = GesteEcran.Cle("Informations", RoutesClients.ChampNotes),
    };

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var issue = await EcritureClients.JouerAsync(geste, ct);
        return issue is IssueGeste.Refus refus
            ? refus with { Erreurs = [.. refus.Erreurs.Select(e => ClesDeFiche.TryGetValue(e.Champ, out var cle) ? e with { Champ = cle } : e)] }
            : issue;
    }
}
