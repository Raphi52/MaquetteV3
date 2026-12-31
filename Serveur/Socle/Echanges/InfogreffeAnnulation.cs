using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce que l'annulation d'une commande a fait : le flux a-t-il été trouvé, le refus part-il à Infogreffe, ou pourquoi rien n'a été écrit.</summary>
public sealed record BilanAnnulationInfogreffe(bool Trouve, bool Refus, string? Erreur = null);

/// <summary>
/// L'AGENT ANNULE UNE COMMANDE D'INFOGREFFE QUI ATTEND SON IMAGE (écran « Actes web non transmis ») : son flux est annulé, et Infogreffe
/// reçoit un refus -- sans lui, elle ne recevrait jamais de réponse. Lot 23 du plan-30d57fd7 (31/12/2026).
///
/// SOURCE (RIG v2, tag Release/2026.6.6) : CmdWebReponseEdiSortant.AnnulerCommande (Edi\DLL\EdiMetier\EdiCmdWeb\CmdWebReponseEdiSortant.cs) :
///   - un seul retour par commande : aucun refus si une réponse existe déjà, ni pour une commande du site du greffe (émetteur 00000000) ;
///   - la réponse KO porte LIBELLE_ANNULATION, la référence « commande (suivi) », et part avec les autres réponses ;
///   - le flux passe à l'état Annulé, son motif gardé ; l'annulation et le refus ensemble ou pas du tout.
/// Tant que le flux reste « extrait », l'intégration le reprend et repose la commande sur l'acte (InfogreffeCommandes.PieceAsync) : l'annuler
/// est aussi ce qui empêche l'acte de revenir dans la liste. RIEN N'EST ENVOYÉ ici : la réponse attend son fichier (ConstruireAsync).
/// </summary>
public static class AnnulationCommandeInfogreffe
{
    /// <summary>LIBELLE_ANNULATION de RIG v2.</summary>
    public const string Libelle = "Commande annulée par le greffe : document non disponible.";

    /// <summary>Annule le flux <paramref name="idFlux"/> du greffe, s'il attend encore ; les <paramref name="reglages"/> ne sont lus que si un refus est dû.</summary>
    public static async Task<BilanAnnulationInfogreffe> AnnulerAsync(SqlConnection commune, string greffe, int idFlux, Func<ReglagesInfogreffe> reglages, string motif, DateTime le, CancellationToken ct)
    {
        byte[]? flux;
        bool repondu;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("""
            SELECT f.Flux, CASE WHEN EXISTS (SELECT 1 FROM edi.FluxSortant AS s WHERE s.CodeEdi = @edi AND s.CodeGreffe = @g AND s.RigId = f.Id) THEN 1 ELSE 0 END
            FROM edi.FluxEntrant AS f WITH (UPDLOCK, HOLDLOCK) WHERE f.Id = @id AND f.CodeEdi = @edi AND f.CodeGreffe = @g AND f.Etat = @extrait
            """, commune, tx))
        {
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
            cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = CommandesInfogreffe.CodeEdi });
            cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
            cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxEntrant.Extrait });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return new BilanAnnulationInfogreffe(false, false);
            (flux, repondu) = (r.IsDBNull(0) ? null : (byte[])r[0], r.GetInt32(1) == 1);
        }
        var refus = !repondu && !await CommandesInfogreffe.SiteLocalAsync(commune, tx, idFlux, ct);
        if (refus)
        {
            string suivi, reference;
            byte[] reponse;
            try
            {
                var commande = CommandeInfogreffe.Lire(flux ?? []);
                if (commande.document is not [var document])
                    return new BilanAnnulationInfogreffe(true, false, $"Flux {idFlux.ToString(CultureInfo.InvariantCulture)} : un seul document commandé attendu.");
                (suivi, reference) = (document.identifiantSuiviCommande ?? "", commande.identifiantCommande?.referenceCommande ?? "");
                var r = reglages();
                reponse = ReponseInfogreffe.Composer(r, CommandesInfogreffe.Codes(r, greffe), le, [(suivi, reference, ReponseInfogreffe.Ko, Libelle)]).Octets();
            }
            catch (InvalidOperationException e)
            {
                return new BilanAnnulationInfogreffe(true, false, $"Le refus à Infogreffe ne peut pas être préparé : {e.Message}");
            }
            await FluxSortants.EcrireAsync(commune, tx, CommandesInfogreffe.CodeEdi, greffe, idFlux, EtatsFluxSortant.Extrait, reponse, "XML", $"{reference} ({suivi})", null, le, ct);
        }
        await FluxEntrants.ModifierFluxAsync(commune, tx, idFlux, EtatsFluxEntrant.Annule, null, motif, ct);
        await tx.CommitAsync(ct);
        return new BilanAnnulationInfogreffe(true, refus);
    }
}
