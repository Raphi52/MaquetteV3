using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Le client propose quand un depot des comptes regularise une injonction payee au depot (SURV_NO_FACT_BY_TYPE_DEC) : la demande passe dans l'affaire de l'injonction, et le siege a creer en client
/// divers laisse la place a celui qui a paye. SOURCE (RIG v2, version 2026.6.6, defaut 41776) : PROC_DCA.cs, SelectionnerClientAffaire (:882-961), _GetIdPayeurReglementsDemande (:802-818),
/// _GetClientUtilisable (:819-836). Dans l'ordre : le seul payeur des reglements saisis sur l'arrivee de la demande, le client de la derniere facture de l'affaire, le payeur de son dernier
/// reglement ; jamais un client en sommeil, en compte, ni le client d'attente. Un client deja enregistre (celui du dernier depot) reste. Lot 23 du plan-30d57fd7, 31/12/2026.
/// </summary>
internal static class ClientInjonctionDca
{
    internal static async Task<FacturationV2.ClientChoisi?> ProposerAsync(GesteEnCours geste, int idAffaire, int? idDemande, CancellationToken ct)
    {
        if (idAffaire <= 0 || (await geste.ColonnesAsync("fac.Ventilation", ct)).Count == 0) return null;
        const string pasEnAttente = "v.IdClient > 0 AND NOT EXISTS (SELECT 1 FROM fac.Client AS a WHERE a.Id = v.IdClient AND a.NumeroCompte = '99999999')";
        foreach (var sql in new[]
        {
            $"""
             SELECT MIN(v.IdClient) FROM fac.Encaissement AS e JOIN fac.Ventilation AS v ON v.IdEncaissement = e.Id
             WHERE e.IdArrivee = (SELECT NULLIF(IdArrivee, 0) FROM rcs.Demande WHERE Id = @d) AND {pasEnAttente} HAVING COUNT(DISTINCT v.IdClient) = 1
             """,
            """
            SELECT TOP (1) f.IdClient AS FACTU_ID_CLIEN FROM fac.Facture AS f JOIN rcs.Demande AS d ON d.NumeroDemande = f.NumeroDemande WHERE d.IdAffaire = @a
            ORDER BY f.DateFacture DESC, f.NumeroFacture DESC
            """,
            $"""
             SELECT TOP (1) v.IdClient AS VENTI_ID_CLIEN FROM fac.Encaissement AS e JOIN fac.Ventilation AS v ON v.IdEncaissement = e.Id
             WHERE v.IdAffaire = @a AND {pasEnAttente} ORDER BY e.DateEncaissement DESC, e.Id DESC
             """,
        })
        {
            int? id;
            await using (var r = await geste.LireAsync(sql, ct, new SqlParameter("@a", idAffaire), new SqlParameter("@d", (object?)idDemande ?? DBNull.Value)))
                id = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
            if (id is { } trouve && await FacturationV2.ClientActifAsync(geste, trouve, ct) is { Type: not "C" } client) return client;
        }
        return null;
    }
}
