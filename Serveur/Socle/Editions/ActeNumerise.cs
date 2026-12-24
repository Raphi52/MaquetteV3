using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// L'ACTE NUMERISE QU'UNE COMMANDE DELIVRE (ACTE_1_PDF, processus REQUI ; lot 12 du plan-9ec7f16d, 23/12/2026). RIG v2 ne compose rien : le « document » est le PDF de l'acte depose,
/// tel quel, page de garde comprise. Mesure dans RIG_DEV : l'empreinte du document edite est celle que ACTE_DEPOSE garde de l'acte (ACTDP_EMPREINTE_MD5), a l'octet pres. La ligne
/// d'edition nomme l'acte (LGEDT_TEXTE_PARAMETRE, « idActeDepose=1278189 ») ; <see cref="ReprisePiecesDepot.LireAsync"/> lit la piece dans la GED de la base V3 et refuse un fichier
/// dont la taille ou l'empreinte n'est pas celle de l'acte.
/// Une piece de liasse (« idActeDepose=;guidFormaliteVidiged=… ») n'est pas un acte depose : elle n'est pas offerte.
/// </summary>
public static class ActeNumerise
{
    public const string Modele = "ACTE_1_PDF";

    private static readonly Regex Parametre = new(@"^idActeDepose=(\d{1,9})(;|$)", RegexOptions.CultureInvariant);

    /// <summary>Les actes des editions non produites de <paramref name="ids"/> dont la piece est dans la GED de la base.</summary>
    private static async Task<Dictionary<int, (int Acte, Guid Piece)>> ActesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var actes = new Dictionary<int, (int, Guid)>();
        if (ids.Count == 0) return actes;
        var parametres = new List<(int Edition, int Acte)>();
        await using (var cmd = new SqlCommand($"""
            SELECT d.DMNED_ID_DMNED, l.LGEDT_TEXTE_PARAMETRE FROM v2.DEMANDE_EDITION AS d JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_LGEDT = d.DMNED_ID_LGEDT
            WHERE d.DMNED_ID_DMNED IN ({string.Join(", ", ids)}) AND d.DMNED_NUM_DOCUMENT_EDITION IS NULL AND d.DMNED_CODE_MAQUETTE = '{Modele}'
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                if (!r.IsDBNull(1) && Parametre.Match(r.GetString(1).Trim()) is { Success: true } m) parametres.Add((r.GetInt32(0), int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
        if (parametres.Count == 0) return actes;
        await using (var cmd = new SqlCommand($"""
            SELECT a.Id, a.GuidDocument FROM rcs.ActeDepose AS a WHERE a.Id IN ({string.Join(", ", parametres.Select(p => p.Acte).Distinct())}) AND a.GuidDocument IS NOT NULL
              AND EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_GUID_VIDIGED = a.GuidDocument AND g.GDRG_BASE_VIDIGED = 'DEPOT' AND (g.GDRG_FICHIER IS NOT NULL OR g.GDRG_FICHIER_PDF IS NOT NULL))
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                foreach (var (edition, acte) in parametres.Where(p => p.Acte == r.GetInt32(0))) actes[edition] = (acte, r.GetGuid(1));
        return actes;
    }

    /// <summary>Le PDF de l'acte que l'edition delivre ; null : ce n'est pas un acte numerise, ou sa piece n'est pas dans la GED de la base.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, CancellationToken ct)
        => (await ActesAsync(cn, [id], ct)).TryGetValue(id, out var a)
            ? new DocumentEdition($"Acte numérisé {a.Acte}.pdf", "application/pdf", (await ReprisePiecesDepot.LireAsync(cn, a.Acte, a.Piece, ct)).Pdf) : null;

    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct) => (await ActesAsync(cn, ids, ct)).Keys;
}
