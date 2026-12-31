using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>
/// LA LIASSE XML D'UNE DEMANDE, telle que l'etape « fichiers EDI » (X_EDI) de MDEMANDE et de XDEMANDE la montre (lot 2 du plan-30d57fd7, 23/12/2026).
/// SOURCE : Bin Ult Dot Net\ULT_CRIBAUD_NET\ULT_LIACF_XML.cs -- la liasse CFE de la demande (DEMAT_LIASSE_CFE : xml, xmlt, paiement, complement), sinon son depot
/// d'actes (DEMAT_DAS), sinon son depot de comptes (DEMAT_DCA) ; les mises a jour recues ensuite (DEMAT_MAJFO, DEMAT_MAJFO_DCA) suivent leur XML. RIG v2 ouvre un
/// onglet Chrome par fichier ; la V3 rend les fichiers a l'ecran. Le fichier d'une notification (DEMAT_NOTIF) vit sur le disque du greffe, pas dans la base : non repris.
/// </summary>
internal static class LiasseDemandeV2
{
    internal const string Aucune = "Cette demande n'a pas de liasse dématérialisée.";

    private const string Fonctionnel = "Liasse", Technique = "Liasse technique", Paiement = "Paiement", Complement = "Complément";

    private sealed record Source(string Table, string Cle, string Demande, (string Titre, string Colonne)[] Fichiers, string TableMaj, string CleMaj);

    private static readonly Source[] Sources =
    [
        new("v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", "DMTLCF_ID_DMND",
            [(Fonctionnel, "DMTLCF_XML"), (Technique, "DMTLCF_XMLT"), (Paiement, "DMTLCF_XML_PAIEMENT"), (Complement, "DMTLCF_XML_COMPLEMENT")], "v2.DEMAT_MAJFO", "MAJFO_ID_DMTLCF"),
        new("v2.DEMAT_DAS", "DMTDAS_ID_DMTDAS", "DMTDAS_ID_DMND",
            [(Fonctionnel, "DMTDAS_XML_FONCTIONNEL"), (Technique, "DMTDAS_XML_TECHNIQUE"), (Paiement, "DMTDAS_XML_PAIEMENT")], "v2.DEMAT_MAJFO", "MAJFO_ID_DMTDAS"),
        new("v2.DEMAT_DCA", "DMTDCA_ID_DMTDCA", "DMTDCA_ID_DMND",
            [(Fonctionnel, "DMTDCA_XML"), (Technique, "DMTDCA_XMLT"), (Paiement, "DMTDCA_XML_PAIEMENT")], "v2.DEMAT_MAJFO_DCA", "MAJFO_ID_DMTDCA"),
    ];

    internal static async Task<LiassesDemande> LireAsync(SqlConnection cn, int idDemande, CancellationToken ct)
    {
        foreach (var s in Sources)
        {
            if (!(await LectureDemande.ColonnesAsync(cn, null, s.Table, ct)).IsSupersetOf([s.Cle, s.Demande, .. s.Fichiers.Select(f => f.Colonne)])) continue;
            var liasses = await LignesAsync(cn, $"SELECT TOP (1) {s.Cle}, {string.Join(", ", s.Fichiers.Select(f => f.Colonne))} FROM {s.Table} WHERE {s.Demande} = @id ORDER BY {s.Cle}", idDemande, ct);
            if (liasses.Count == 0) continue;
            string[] maj = ["MAJFO_XML_FONCTIONNEL", "MAJFO_XML_TECHNIQUE"];
            var suites = (await LectureDemande.ColonnesAsync(cn, null, s.TableMaj, ct)).IsSupersetOf([s.CleMaj, "MAJFO_ID_MAJFO", .. maj])
                ? await LignesAsync(cn, $"SELECT {string.Join(", ", maj)} FROM {s.TableMaj} WHERE {s.CleMaj} = @id ORDER BY MAJFO_ID_MAJFO", Convert.ToInt32(liasses[0][0]), ct) : [];
            var fichiers = new List<FichierLiasse>();
            void Ajouter(string titre, object? contenu)
            {
                if (contenu is string xml && !string.IsNullOrWhiteSpace(xml)) fichiers.Add(new FichierLiasse(titre, xml));
            }
            for (var i = 0; i < s.Fichiers.Length; i++)
            {
                Ajouter(s.Fichiers[i].Titre, liasses[0][i + 1]);
                if (i < maj.Length) for (var n = 0; n < suites.Count; n++) Ajouter($"{s.Fichiers[i].Titre}, mise à jour {n + 1}", suites[n][i]);
            }
            return new LiassesDemande([.. fichiers], fichiers.Count == 0 ? "La liasse de cette demande n'a aucun fichier XML dans la base." : null);
        }
        return await NotificationBrisAsync(cn, idDemande, ct) ?? new LiassesDemande([], Aucune);
    }

    /// <summary>La notification BRIS de la demande (ULT_RCS_ADMIN_NET, ULT_BRISNTF_V) : son document dans la GED, et ou en est la reponse du greffe (lot 19 du plan-30d57fd7).</summary>
    private static async Task<LiassesDemande?> NotificationBrisAsync(SqlConnection cn, int idDemande, CancellationToken ct)
    {
        if (!(await LectureDemande.ColonnesAsync(cn, null, "v2.BRIS_NOTIF", ct)).IsSupersetOf(["BRSNTF_ID_DMND", "BRSNTF_GUID_BRIS_PDF"])) return null;
        var lues = await LignesAsync(cn, "SELECT TOP (1) UPPER(CONVERT(varchar(40), BRSNTF_GUID_BRIS_PDF)), RTRIM(BRSNTF_IDENTIFIANT_BRIS), RTRIM(BRSNTF_ETAT_TRAITEMENT), RTRIM(BRSNTF_CODE_ETAT_TRAITEMENT) FROM v2.BRIS_NOTIF WHERE BRSNTF_ID_DMND = @id ORDER BY BRSNTF_ID_BRSNTF DESC", idDemande, ct);
        if (lues is not [[var guid, var identifiant, var etat, var code]]) return null;
        var reponse = etat switch
        {
            RegistresEuropeens.EtatIntegre => "à traiter. Validez la demande pour l'accepter, refusez-la pour la rejeter : le motif du refus part dans la réponse.",
            RegistresEuropeens.EtatTraite => "traitée, sa réponse va être préparée.",
            RegistresEuropeens.EtatEnvoye => code is "TRAITE_OK" ? "acceptée, la réponse est préparée." : "rejetée, la réponse est préparée.",
            _ => "traitée, mais sa réponse n'a pas pu être préparée : voyez le journal des échanges.",
        };
        return new LiassesDemande([], $"Notification BRIS {identifiant} : {reponse}", guid as string);
    }

    private static async Task<List<object?[]>> LignesAsync(SqlConnection cn, string sql, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<object?[]>();
        while (await r.ReadAsync(ct)) lignes.Add([.. Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? null : r.GetValue(i))]);
        return lignes;
    }
}
