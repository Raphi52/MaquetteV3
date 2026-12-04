using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « CLIENTS EN COMPTE » DE L'EXPRESSO (PROC_GCLIENT) : SUPPRIMER les comptes PC cochés dans la liste (plan-0b5d53ce, lot 21,
// « Expresso 2/6 », 04/12/2026). Lecteur : LecteurClientsExpresso.cs (LecteurClientsEnCompte). Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmListeClients.frm,
// cmdSupprimer_Click (:566-699). Dans son ordre :
//   - :591 : seul un compte PC se supprime (IS_PC = rec.Client.EstComptePc) ;
//   - :599 : refus s'il a une facture (FACTURE.FACTU_ID_CLIEN) ;
//   - :611 : refus s'il a un encaissement (VENTILATION.VENTI_ID_CLIEN) ;
//   - :623 : refus s'il est lié à une PC métier (PROCEDURE_COLLECTIVE.PRCLL_ID_CLIEN, numéro PRCLL_NUM_PC) ;
//   - :635 : refus s'il est lié à une prévention (PREVENTION.PREVE_ID_CLIEN, numéro PREVE_NUM_PRV) ;
//   - :648 : refus s'il est répertorié (REPERTORIE.PRTRP_ID_CLIEN) ;
//   - :662 : confirmation (« Confirmez-vous la suppression ? », portée par le descripteur : Confirmations) ;
//   - :669 : suppression des adresses (CLIAD_ID_CLIEN), :683 des contacts (CLICO_ID_CLIEN), :694 des soldes
//     (CLIENT_SOLDE.CLISO_ID_CLIEN), :697 du client.
// Les messages VB6 sont repris au mot près.
//
// ÉCRITURES : le client et ses adresses et contacts sont les fiches partagées rec.* (la recopie porte leur suppression vers v2.* :
// Serveur/Recopie/Applicateur.cs:189-201) ; les soldes s'écrivent directement dans v2.CLIENT_SOLDE, comme la fiche client
// (EcritureClients.cs:151). Chaque écriture passe dans LA transaction du geste (EcrivainEcran.cs, JouerAsync).
//
// TOUT OU RIEN, LIGNE PAR LIGNE : tous les clients cochés sont contrôlés AVANT la première écriture. Une seule ligne refusée et rien
// n'est supprimé : chaque ligne refusée est en rouge avec le motif VB6 qui la bloque (IssueGeste.Ligne). Le greffe relance ensuite
// sans les lignes rouges.
//
// NON REPRIS (nommés) :
//   - « Générer les mots de passe » (cmdGenrereMdps_Click, :709) : écrit un secret (CLIENT.CLIEN_MDP, :733-735). fix-ok: cause vérifiée le 04/12/2026 :
//     la V3 ne garde aucun mot de passe (SOC-001 CA08, docs/reconstruction/recopie.md:762) ; l'écrire serait une décision de sécurité, à prendre
//     par l'utilisateur. Aucune trace de « décision de l'utilisateur » dans le plan ;
//   - l'impression de la liste (frmEditionListeClient) : faite, EcrivainListeClients.cs (PROC_CLILISTE) ;
//   - « Nouveau » (la fiche d'un client) : PROC_FCLIENT (EcritureClients.cs) ;
//   - la demande de clôture des soldes (DemandeClotureeV2) : la suppression VB6 n'en tient pas compte, ni la V3 ici ;
//     le journal des gestes la remplace, comme pour les tiers payeurs (EcrivainTiersPayeursExpresso.cs).
// TRACE : famille « client », « a supprime » (une par client supprimé).
// fix-ok: cause mesurée le 04/12/2026 : aucun défaut de comportement à corriger, c'est un écrivain neuf du lot 21 ; les retouches
// faites depuis (nom de variable ids2 -> idsSupprimes, phrase du commentaire d'écritures) ne changent pas ce que le geste écrit.
// ============================================================

/// <summary>L'écrivain de la liste des clients en compte : SUPPRIMER les lignes cochées (Agir « Supprimer les clients cochés »).</summary>
internal sealed class EcrivainClientsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GCLIENT";
    public string Ecran => "Clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste de la liste : le bouton « Valider » de son descripteur (Pont/EcransGeneres/ExpressoClients.cs).</summary>
    internal const string Supprimer = "Supprimer les clients cochés";

    /// <summary>Rien n'est coché : la liste VB6 supprime le client sélectionné, la V3 ne supprime rien sans sélection.</summary>
    internal const string SelectionVide = "Sélection vide : aucun client n'est coché. Cochez au moins un client.";

    /// <summary>Le message de tout refus : une ligne refusée arrête le geste entier (tout ou rien), les lignes rouges disent pourquoi.</summary>
    internal const string RienSupprime = "Suppression refusée : rien n'est supprimé. Les lignes en rouge disent pourquoi.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Supprimer
        ? SupprimerAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des clients en compte."));

    /// <summary>Un client de la liste (rec.Client, type C) : son identifiant, son abrégé, son nom et s'il est compte PC.</summary>
    private sealed record ClientEnCompte(int Id, string Abrege, string Nom, bool EstComptePc);

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids;
        if (ids.Length == 0) return IssueGeste.Refuser(SelectionVide);

        // Les contrôles de TOUTES les lignes d'abord : rien n'est écrit tant qu'une ligne est refusée.
        var refus = new List<ChampEnErreur>();
        var clients = new List<ClientEnCompte>();
        foreach (var id in ids)
        {
            if (CriteresConsultation.Entier(id) is not { } n || await LireAsync(geste, n, ct) is not { } client)
            {
                refus.Add(IssueGeste.Ligne(id, "Ce client ne figure pas parmi les clients en compte du greffe."));
                continue;
            }
            if (await MotifAsync(geste, client, ct) is { } motif) refus.Add(IssueGeste.Ligne(id, motif));
            else clients.Add(client);
        }
        if (refus.Count > 0) return IssueGeste.Refuser(RienSupprime, refus);

        // frmListeClients.frm:669-697 : adresses, contacts, soldes, puis le client.
        foreach (var c in clients)
        {
            await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE IdClient = @id", ct, new SqlParameter("@id", c.Id));
            await geste.EcrireAsync("DELETE FROM rec.ClientContact WHERE IdClient = @id", ct, new SqlParameter("@id", c.Id));
            await geste.EcrireAsync("DELETE FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = @id", ct, new SqlParameter("@id", c.Id));
            await geste.EcrireAsync("DELETE FROM rec.Client WHERE Id = @id", ct, new SqlParameter("@id", c.Id));
        }

        var idsSupprimes = clients.Select(c => c.Id.ToString(CultureInfo.InvariantCulture)).ToArray();
        var traces = clients.Select(c => new TraceGeste("client", $"le client {c.Abrege}", c.Id.ToString(CultureInfo.InvariantCulture), "a supprime", c, null)).ToArray();
        var message = clients.Count == 1
            ? $"Suppression réussie : le client {clients[0].Abrege} ({clients[0].Nom}) est supprimé."
            : $"Suppression réussie : {clients.Count} clients sont supprimés.";
        return IssueGeste.Ecrit(message, idsSupprimes, traces);
    }

    /// <summary>Le motif qui refuse la suppression d'un client, dans l'ordre de cmdSupprimer_Click, ou null : il peut partir.</summary>
    private static async Task<string?> MotifAsync(GesteEnCours geste, ClientEnCompte c, CancellationToken ct)
    {
        // frmListeClients.frm:591-596 : un client standard ne se supprime pas, il se passe en sommeil.
        if (!c.EstComptePc) return "Ce client n'est pas un compte PC. Il ne peut être supprimé. Passez ce client en sommeil pour le rendre inactif.";
        // :599-608 : une facture.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC ne peut être supprimé car il est associé à une ou plusieurs factures.";
        // :611-620 : un encaissement.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC ne peut être supprimé car il est associé à un ou plusieurs encaissements.";
        // :623-632 : une PC métier, avec son numéro.
        if (await TexteAsync(geste, "SELECT TOP (1) ISNULL(PRCLL_NUM_PC, '') FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_CLIEN = @id", c.Id, ct) is { } pc)
            return $"Ce compte PC est associé à une PC métier existante : {pc}";
        // :635-645 : une prévention, avec son numéro.
        if (await TexteAsync(geste, "SELECT TOP (1) ISNULL(PREVE_NUM_PRV, '') FROM v2.PREVENTION WHERE PREVE_ID_CLIEN = @id", c.Id, ct) is { } prevention)
            return $"Ce compte est associé à une prévention existante : {prevention}";
        // :648-657 : répertorié.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.REPERTORIE WHERE PRTRP_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC est repertorié.";
        return null;
    }

    private static async Task<int> NombreAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>La première valeur de la requête, null s'il n'y a aucune ligne (une valeur NULL rend « »).</summary>
    private static async Task<string?> TexteAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>Le client, s'il est un client en compte (CLIEN_TYPE = 'C', ChargeList :879) ; un client divers ne se supprime pas ici.</summary>
    private static async Task<ClientEnCompte?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT c.Id, c.Abrege, c.Nom, c.EstComptePc FROM rec.Client AS c WITH (UPDLOCK)
            WHERE c.Id = @id AND c.Type = 'C'
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new ClientEnCompte(id, FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"), r.GetBoolean(r.GetOrdinal("EstComptePc")));
    }
}
