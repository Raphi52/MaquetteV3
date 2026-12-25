using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Chronologique;

/// <summary>
/// GARDER LES LETTRES DE RECLAMATION ET DE REFUS A FACTURER JUSQU'A LEUR FACTURE (SED-017, lot 16 du plan-78e3a1ea, 21/12/2026).
///
/// RIG v2 : une reclamation, ou un refus non facture, d'un depot laisse une ligne RECLAMATION_REFUS_A_FACTURER (DossierRCS.AddReclamationRefus,
/// RigMetier\_Dossier\DossierRCS.cs:327-345 : dossier ou non-inscrit, demande, exercice, date, procedure, etat N ou O, mode d'envoi) ; la facture
/// du depot suivant la reprend (ses articles) et lui donne son numero (RRAFA_NUMERO_FACTURE). La V3 le fait deja : les depots ecrivent la ligne
/// (ReclamationRefusV2.AFacturerAsync) et leur facture la reprend et la numerote (FacturationV2.RefusNonFacturesAsync,
/// ReclamationsNonFactureesAsync). MAIS le menage de nuit de RIG v2 efface la ligne avec sa demande abandonnee (RigArchivage\Menage\Demande.cs:
/// 135-137, DeleteDependance), facturee ou non : une lettre pas encore facturee disparaissait avec ses frais. La purge de la V3 (SED-016,
/// PurgeDemandes) l'avait reprise telle quelle.
///
/// CE QUE FAIT CE LOT : la purge garde (etat T, motif <see cref="MotifGarde"/>) toute demande abandonnee qui porte une lettre encore a
/// facturer -- sans numero de facture, ou un numero vide, comme la facture les lit (NULLIF) ; facturee, la lettre ne retient plus sa demande et
/// part avec elle ; et <see cref="ListeAsync"/> montre au greffe les lettres qui attendent leur facture.
/// </summary>
internal static class LettresAFacturer
{
    /// <summary>Le motif de garde de la purge (sed.PurgeDemande.Motif, journal des gestes).</summary>
    internal const string MotifGarde = "lettre de réclamation ou de refus à facturer";

    /// <summary>La condition SQL « la demande <paramref name="idDemande"/> porte une lettre encore a facturer » (la purge l'emploie).</summary>
    internal static string Garde(string idDemande)
        => $"EXISTS (SELECT 1 FROM v2.RECLAMATION_REFUS_A_FACTURER AS rr WHERE rr.RRAFA_ID_DMND = {idDemande} AND NULLIF(RTRIM(rr.RRAFA_NUMERO_FACTURE), '') IS NULL)";

    /// <summary>
    /// Les lettres du greffe (ou du dossier de numero de gestion <paramref name="dossier"/>) encore a facturer, et aussi les facturees si
    /// <paramref name="toutes"/> ; les plus anciennes d'abord. Lecture seule ; une base sans la table n'a aucune lettre.
    /// </summary>
    internal static async Task<LettreAFacturer[]> ListeAsync(SqlConnection cn, string? dossier, bool toutes, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(cn, null, "v2.RECLAMATION_REFUS_A_FACTURER", ct)) return [];
        var avecDemande = await LecteurArticles.TableAsync(cn, null, "rcs.DemandeLiee", ct);
        await using var cmd = new SqlCommand($"""
            SELECT x.RRAFA_ID_RRAFA, RTRIM(ISNULL(x.RRAFA_CODE_ETAT, '')), RTRIM(ISNULL(x.RRAFA_MODE_ENVOI, '')), x.RRAFA_DATE_CREATION,
                   NULLIF(RTRIM(x.RRAFA_CODE_PROSS), ''), {(avecDemande ? "RTRIM(d.DMND_NUM_DEMANDE), RTRIM(d.DMND_ETAT_DEMANDE)" : "NULL, NULL")},
                   g.NumeroGestion, x.RRAFA_ID_NINSC, NULLIF(RTRIM(x.RRAFA_NUMERO_FACTURE), '')
            FROM v2.RECLAMATION_REFUS_A_FACTURER AS x
            {(avecDemande ? "LEFT JOIN rcs.Demande AS d ON d.DMND_ID_DMND = x.RRAFA_ID_DMND" : "")}
            LEFT JOIN rcs.Dossier AS g ON g.Id = x.RRAFA_ID_DSRCS
            WHERE (@toutes = 1 OR NULLIF(RTRIM(x.RRAFA_NUMERO_FACTURE), '') IS NULL)
              AND (@dossier IS NULL OR g.NumeroGestion = @dossier)
            ORDER BY x.RRAFA_DATE_CREATION, x.RRAFA_ID_RRAFA
            """, cn) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@toutes", toutes);
        cmd.Parameters.AddWithValue("@dossier", string.IsNullOrWhiteSpace(dossier) ? DBNull.Value : dossier.Trim());
        var lues = new List<LettreAFacturer>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? T(int k) => r.IsDBNull(k) ? null : Convert.ToString(r.GetValue(k), CultureInfo.InvariantCulture);
            var etat = T(1);
            lues.Add(new LettreAFacturer(r.GetInt32(0), etat == "O" ? "refus" : etat == "N" ? "réclamation" : etat ?? "", T(2) ?? "", r.GetDateTime(3),
                T(4), T(5), T(6), T(7), r.IsDBNull(8) ? null : r.GetInt32(8), T(9)));
        }
        return [.. lues];
    }
}
