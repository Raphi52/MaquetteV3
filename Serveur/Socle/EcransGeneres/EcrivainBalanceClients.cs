using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// fix-ok: cause mesurée le 04/12/2026 par tests/ParcoursCompletCheck : « Visualiser » rendu « démonstration » (PROC_CLIBALANCE). Le pont
// (Pont/EcranGenere.cs:211-214) refuse un geste d'état sans identifiant de ligne ; l'écran envoie les lignes à l'écran (FormeEtat.tsx). L'état
// pose donc les lignes portées par le geste (BalanceClients.Retenues), toutes celles des critères sans identifiant.
// « BALANCE DES CLIENTS » (PROC_CLIBALANCE) : VISUALISER l'état (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026).
// Lecteur et requête : LecteurBalanceClients.cs (BalanceClients.Interne). Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : frmBalanceClients.frm, cmdImprimer_Click (:280-770) : « Visualiser » pose l'état Crystal Expresso_BalanceClient.rpt
// (:710) avec son titre (:712-727) et la table des lignes (##BALANCE_CLIEN, :698-699). RIG v2 l'affiche à l'écran et ne pose aucune
// demande ; la V3 n'a pas de générateur Crystal (EditionsEtatsV2.cs) : l'état est posé dans la file des éditions, comme les autres
// états de l'Expresso (EcrivainEditionTarifs.cs, EcrivainJournalCaisse.cs).
//
// ÉCRITURES : la file des éditions seulement (v2.DEMANDE_EDITION, par EditionsEtatsV2.PoserAsync) et le journal des gestes (une trace).
// Aucune ligne de la base n'est modifiée. Le total du pied de l'état est la somme du TTC : l'état Crystal ne se décode pas
// (formules non lues dans le .rpt) -- hypothèse marquée, à confirmer au greffe.
//
// CONTROLES (avant toute écriture) : la période (fin avant début, date illisible) en rouge sur « Période » ; aucune ligne : « Aucun élément
// trouvé » (RigCrystalReport.NbLignes == 0, EditionsEtatsV2.AucunElement).
// TRACE : famille « demande », « a cree » (la demande d'édition posée).
// ============================================================

/// <summary>L'écrivain de la balance des clients : Visualiser, qui pose l'état dans la file des éditions.</summary>
internal sealed class EcrivainBalanceClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIBALANCE";
    public string Ecran => "Balance des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur : le bouton « Visualiser » de l'état (ExpressoClients.cs).</summary>
    internal const string Visualiser = "Visualiser";

    /// <summary>Le processus de la file : le code de menu VB6 (CLIBALANCE), comme ARTEDITTARIF pour l'état des tarifs.</summary>
    internal const string Processus = "CLIBALANCE";

    /// <summary>Le fichier Crystal de RIG v2 (Maquette Crystal\Expresso_BalanceClient.rpt, frmBalanceClients.frm:710).</summary>
    internal const string NomRpt = "Expresso_BalanceClient.rpt";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Visualiser
        ? VisualiserAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la balance des clients : RIG v2 n'a que « {Visualiser} »."));

    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (criteres, motif, champ) = CriteresBalance.Lire(libelle => DemandeClotureeV2.Saisi(geste, libelle), geste.Maintenant);
        if (criteres is null) return IssueGeste.Refuser(IssueGeste.Champ(CriteresGeneraux, champ!, motif!));

        // Les lignes à l'écran (FormeEtat.tsx : le geste porte leurs identifiants) : l'état pose celles-là, comme l'état tarif (EcrivainEditionTarifs).
        var ids = new List<int>();
        foreach (var ligne in geste.Demande.Ids)
            if (CriteresConsultation.Entier(ligne) is { } n) ids.Add(n);
            else return IssueGeste.Refuser($"Ligne illisible : « {ligne} ».");
        var retenues = BalanceClients.Retenues(ids);
        var requete = BalanceClients.Etat(criteres, retenues);
        int lignes;
        decimal total;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(q.Ttc), 0) FROM ({BalanceClients.Interne(criteres)}) AS q WHERE {retenues}", ct))
        {
            await r.ReadAsync(ct);
            lignes = r.GetInt32(0);
            total = r.GetDecimal(1);
        }
        if (lignes == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);

        var titre = criteres.Titre;
        var id = await EditionsEtatsV2.PoserAsync(geste, new EditionsEtatsV2.Etat(Processus, titre, NomRpt, requete, lignes, total), ct);
        return IssueGeste.Ecrit($"{titre} : {lignes} ligne(s) posée(s) dans la file des éditions.", [],
            new TraceGeste("demande", $"la {titre.ToLowerInvariant()}", id.ToString(System.Globalization.CultureInfo.InvariantCulture), "a cree",
                null, new { Etat = NomRpt, Lignes = lignes, Total = total }));
    }

    /// <summary>Le titre de la section des critères du descripteur (ExpressoClients.cs) : où le refus met son champ en rouge.</summary>
    internal const string CriteresGeneraux = "Critères généraux";
}
