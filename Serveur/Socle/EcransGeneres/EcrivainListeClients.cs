using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « ÉDITION DE LA LISTE DES CLIENTS » (PROC_CLILISTE) : VISUALISER l'état (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026).
// Lecteur et requête : LecteurListeClients.cs (CriteresListe, ListeClients). Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : frmEditionListeClient.frm, cmdImprimer_Click (:438-522) : sans adresse, l'état Expresso_ListeClients.rpt (:507, m_LancerCrystal :652) ;
// avec adresses, une table temporaire (m_RemplirCrystal :825-994) puis Expresso_ListeClientsAdresse.rpt (:972). Les mêmes critères (m_PreparerCritere :737).
// Au moins un groupe, un statut et un type cochés (:463-494) : une liste déroulante ne peut pas les décocher tous (écart nommé, LecteurListeClients.cs).
//
// RIG v2 n'écrit RIEN dans la base pour ce document : l'état est posé dans la file des éditions (EditionsEtatsV2.PoserAsync), comme la balance.
//
// CONTROLES (avant toute écriture) : un groupe absent de la table des groupes (v2.CLIENT_GROUPE_REF) : en rouge sur « Groupes de clients » ;
// une ligne illisible : refusée ; aucune ligne : « Aucun élément trouvé » (RigCrystalReport.NbLignes == 0), rien n'est posé.
// Les lignes à l'écran sont celles que l'état pose (FormeEtat.tsx porte leurs identifiants, comme la balance) : un client hors de la liste
// (adresse absente avec adresses, groupe inconnu) n'est donc pas imprimé.
// TRACE : famille « demande », « a cree » (la demande d'édition posée).
// ============================================================

/// <summary>L'écrivain de la liste des clients à imprimer : Visualiser, qui pose l'état dans la file des éditions.</summary>
internal sealed class EcrivainListeClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLILISTE";
    public string Ecran => "Édition de la liste des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur : le bouton « Visualiser » de l'état (ExpressoClients.cs).</summary>
    internal const string Visualiser = "Visualiser";

    /// <summary>Le processus de la file : le code de menu VB6 (CLILISTE), comme CLIBALANCE pour la balance.</summary>
    internal const string Processus = "CLILISTE";

    /// <summary>Le fichier Crystal de RIG v2 sans adresse (frmEditionListeClient.frm:400, :675).</summary>
    internal const string NomRptSansAdresse = "Expresso_ListeClients.rpt";

    /// <summary>Le fichier Crystal de RIG v2 avec adresses (frmEditionListeClient.frm:972).</summary>
    internal const string NomRptAvecAdresses = "Expresso_ListeClientsAdresse.rpt";

    /// <summary>Le titre de la section des critères du descripteur (ExpressoClients.cs) : où le refus met son champ en rouge.</summary>
    internal const string CriteresGeneraux = "Critères généraux";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Visualiser
        ? VisualiserAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des clients : RIG v2 n'a que « {Visualiser} »."));

    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var criteres = CriteresListe.Lire(libelle => DemandeClotureeV2.Saisi(geste, libelle));

        // Chaque code de groupe doit exister dans la table des groupes : un code inconnu est en rouge sur son champ.
        var inconnus = await GroupesInconnusAsync(geste, criteres.Groupes, ct);
        if (inconnus.Count > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(CriteresGeneraux, CriteresListe.LibelleGroupes,
                $"Groupe inconnu : « {string.Join("», « ", inconnus)} ». Les codes sont ceux de la table des groupes de clients."));

        // Les lignes à l'écran : l'état ne pose que celles-là.
        var ids = new List<int>();
        foreach (var ligne in geste.Demande.Ids)
            if (CriteresConsultation.Entier(ligne) is { } n) ids.Add(n);
            else return IssueGeste.Refuser($"Ligne illisible : « {ligne} ».");

        int lignes;
        await using (var r = await geste.LireAsync(ListeClients.Nombre(criteres, ids), ct))
        {
            await r.ReadAsync(ct);
            lignes = r.GetInt32(0);
        }
        if (lignes == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);

        var titre = criteres.Titre;
        var nomRpt = criteres.AvecAdresses ? NomRptAvecAdresses : NomRptSansAdresse;
        var id = await EditionsEtatsV2.PoserAsync(geste,
            new EditionsEtatsV2.Etat(Processus, titre, nomRpt, ListeClients.Etat(criteres, ids), lignes, 0m), ct);
        return IssueGeste.Ecrit($"{titre} : {lignes} ligne(s) posée(s) dans la file des éditions.", [],
            new TraceGeste("demande", "la liste des clients", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = nomRpt, Lignes = lignes }));
    }

    /// <summary>Les codes de groupe qui ne figurent pas dans la table des groupes de clients (v2.CLIENT_GROUPE_REF), dans l'ordre saisi.</summary>
    private static async Task<List<string>> GroupesInconnusAsync(GesteEnCours geste, IReadOnlyList<string> groupes, CancellationToken ct)
    {
        if (groupes.Count == 0) return [];
        var connus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync("SELECT R_CLIENTGROU_VALEUR FROM v2.CLIENT_GROUPE_REF", ct))
            while (await r.ReadAsync(ct)) connus.Add(r.GetString(0).Trim());
        return groupes.Where(g => !connus.Contains(g)).ToList();
    }
}
