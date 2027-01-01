using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ANNONCE LEGALE DU MODELE CIBLE (edi.Annonce, EDI-027) : celles du BODACC et celles des journaux sont dans la meme table, Support dit laquelle. Ce que plusieurs ecrans et
/// plusieurs fichiers en demandent est ecrit ici une fois.
/// </summary>
internal static class AnnoncesEdi
{
    /// <summary>Le libelle que le fichier d'un partenaire donne a la famille (« FamilleJugement ») ou a la nature (« NatureJugement ») d'un type d'annonce.</summary>
    /// <param name="support"><see cref="Import.Annonces.Bodacc"/> ou <see cref="Import.Annonces.Journal"/> : chacun a ses libelles.</param>
    /// <param name="alias">L'alias d'edi.TypeAnnonce dans la requete.</param>
    public static string Jugement(string support, string alias, string liste)
        => $"(SELECT eq.CodePartenaire FROM edi.EquivalenceCode AS eq WHERE eq.Partenaire = N'{support}' AND eq.Liste = N'{liste}' AND eq.CodeGreffe = {alias}.{liste})";

    /// <summary>Le numero que la GED (v2.VIDIGED_INDEX.VGIDX_ID_PBLCT, lot 25) donne a l'annonce d'un journal (alias p) : celui de RIG v2 pour une annonce reprise, le sien pour une neuve.</summary>
    public const string NumeroGed = "COALESCE(CASE WHEN p.TableV2 = N'PUBLICITE' THEN CAST(p.IdV2 AS int) END, p.Id)";

    /// <summary>Un evenement de procedure disparait : ses annonces deja envoyees (un bordereau les porte) restent, sans lui ; les autres s'effacent, et les demandes qui les nommaient restent, sans elles.</summary>
    public static async Task DetacherDeLEvenementAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
    {
        const string Retirees = "SELECT Id FROM edi.Annonce WHERE IdEvenement = @id AND ISNULL(NumeroBordereau, N'') = N''";
        foreach (var sql in new[]
                 {
                     $"DELETE FROM rcs.DemandeObjet WHERE IdAnnonceBodacc IN ({Retirees}) OR IdAnnonceJournal IN ({Retirees})",
                     $"DELETE FROM edi.Annonce WHERE Id IN ({Retirees})",
                     "UPDATE edi.Annonce SET IdEvenement = NULL WHERE IdEvenement = @id",
                 })
            await geste.EcrireAsync(sql, ct, new SqlParameter("@id", idEvenement));
    }
}
