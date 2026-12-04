using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// fix-ok: cause mesurée le 04/12/2026 par tests/ParcoursCompletCheck : « Visualiser » rendu « démonstration » (PROC_CLIEVOLSOLDE), même cause que
// la balance : le pont (Pont/EcranGenere.cs:211-214) refuse un geste d'état sans identifiant ; l'état pose les clients à l'écran (leurs identifiants).
// « ÉVOLUTION DU CA DES CLIENTS » (PROC_CLIEVOLSOLDE) : VISUALISER l'état (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026).
// Lecteur et requête : LecteurEvolutionSoldeClients.cs (EvolutionSoldeClients.Interne). Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : frmClientEvolSolde.frm, cmdImprimer_Click (:171-249) : l'état Crystal Expresso_ClientEvolSolde.rpt (:219) avec son titre
// (:221-230). RIG v2 n'écrit RIEN dans la base pour ce document : l'état est posé dans la file des éditions (EditionsEtatsV2.PoserAsync),
// comme la balance et les étiquettes. Le total de l'état est la somme des montants TTC (hypothèse marquée : le .rpt n'est pas décodé).
//
// CONTROLES (avant toute écriture) : fin avant début (:174, en rouge sur « Période ») ; date illisible (en rouge) ; aucune ligne :
// « Aucun élément trouvé » (RigCrystalReport.NbLignes == 0).
// TRACE : famille « demande », « a cree » (la demande d'édition posée).
// ============================================================

/// <summary>L'écrivain de l'évolution du CA : Visualiser, qui pose l'état dans la file des éditions.</summary>
internal sealed class EcrivainEvolutionSoldeClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIEVOLSOLDE";
    public string Ecran => "Évolution du CA des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur : le bouton « Visualiser » de l'état.</summary>
    internal const string Visualiser = "Visualiser";

    /// <summary>Le processus de la file : le code de menu VB6 (CLIEVOLSOLDE, avec sa variante W).</summary>
    internal const string Processus = "CLIEVOLSOLDE";

    /// <summary>Le fichier Crystal de RIG v2 (frmClientEvolSolde.frm:219).</summary>
    internal const string NomRpt = "Expresso_ClientEvolSolde.rpt";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Visualiser
        ? VisualiserAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'évolution du CA : RIG v2 n'a que « {Visualiser} »."));

    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (criteres, motif, champ) = CriteresEvolution.Lire(libelle => DemandeClotureeV2.Saisi(geste, libelle), geste.Maintenant);
        if (criteres is null) return IssueGeste.Refuser(IssueGeste.Champ(CriteresGeneraux, champ!, motif!));

        // Les lignes à l'écran (FormeEtat.tsx : le geste porte les identifiants des clients affichés), comme la balance.
        var ids = new List<int>();
        foreach (var id in geste.Demande.Ids)
            if (CriteresConsultation.Entier(id) is { } n) ids.Add(n);
            else return IssueGeste.Refuser($"Ligne illisible : « {id} ».");
        var retenues = EvolutionSoldeClients.Retenues(ids);
        int lignes;
        decimal total;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(q.Montant), 0) FROM ({EvolutionSoldeClients.Interne(criteres)}) AS q WHERE {retenues}", ct))
        {
            await r.ReadAsync(ct);
            lignes = r.GetInt32(0);
            total = r.GetDecimal(1);
        }
        if (lignes == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);

        var titre = criteres.Titre;
        var idDemande = await EditionsEtatsV2.PoserAsync(geste,
            new EditionsEtatsV2.Etat(Processus, titre, NomRpt, EvolutionSoldeClients.Etat(criteres, retenues), lignes, total), ct);
        return IssueGeste.Ecrit($"{titre} : {lignes} ligne(s) posée(s) dans la file des éditions.", [],
            new TraceGeste("demande", $"l'évolution du CA ({criteres.Population.ToLowerInvariant()})", idDemande.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Etat = NomRpt, Lignes = lignes, Total = total }));
    }

    /// <summary>Le titre de la section des critères du descripteur (ExpressoClients.cs) : où le refus met son champ en rouge.</summary>
    internal const string CriteresGeneraux = "Critères généraux";
}
