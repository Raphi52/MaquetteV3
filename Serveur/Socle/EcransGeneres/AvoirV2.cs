using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUE L'AVOIR REPREND DE LA FACTURE QU'IL ANNULE, au-delà de ses articles en négatif (lot 7 du plan-9ec7f16d, 23/12/2026). Appelé par les deux gestes
/// d'avoir de la « Gestion commerciale » (GestesGestionCommerciale.cs) une fois la facture de l'avoir écrite, dans la même transaction.
///
/// SOURCE (RIG v2, Source\VB6\Exe\Rig\RIG_Factu_Expresso) : FrmGestionGene.frm m_CreerAvoir (:3342-3660) et ModGeneral.bas m_CreerLigneEdition (:1519-1586) --
///   - la facture de l'avoir est CHARGÉE de la facture d'origine (ObjFactu.ChargementSQL, :3501), numéro et montants mis à part : elle garde donc sa désignation, son
///     adresse, son payeur, les références et l'attention du client -- celles de la facture, pas celles du client aujourd'hui ;
///   - la demande de l'avoir garde l'arrivée de celle de la facture et la catégorie de la facturation (« Recuperation_CTGR("FACT") », :3398-3444 ; posées par
///     DemandeClotureeV2.EcrireAsync), et elle est liée au client facturé (« Insert into exprimer », :3482) ;
///   - l'avoir s'édite comme sa facture (m_CreerLigneEdition, :3617) : la ligne FACT_3_IMP, au MÊME destinataire et à la même destination que celle de la facture
///     d'origine ; si la facture n'en a pas, elle est d'abord créée sur elle (Generer_Ligne_Edition, :3304-3312).
/// MESURÉ sur 20 avoirs du greffe tirés au sort (RigV3.Repetition tirer-demandes puis rejouer-guichet) : sans cela, aucun n'était identique à celui de RIG v2.
/// RIG v2 A DEUX ÉCRANS D'AVOIR : celui-ci (Expresso), qui a fait 15 des 20 tirés, et « Gestion commerciale » (PROC_GCOM, MenuFacture.cs DoFaireAvoir), les 5 autres,
/// qui n'écrit ni les références du client ni EXPRIMER et recompose le destinataire. La V3 n'en a qu'un : elle suit le premier, le plus utilisé et le plus complet.
/// ÉCART NOMMÉ : un client sans adresse par défaut fait échouer l'avoir de RIG v2 (« Erreur à la création de la ligne d'édition ») ; la V3 écrit l'avoir et dit
/// qu'il n'a pas de ligne d'édition -- une facture fausse doit pouvoir s'annuler.
/// </summary>
internal static class AvoirV2
{
    private const string Modele = "FACT_3_IMP";

    /// <summary>Complète l'avoir <paramref name="numeroAvoir"/> (demande <paramref name="idDemande"/>) ; rend l'avertissement à montrer, null si tout y est.</summary>
    internal static async Task<string?> CompleterAsync(GesteEnCours geste, string origine, string numeroAvoir, int idDemande, CancellationToken ct)
    {
        await GestesGestionCommerciale.RecopierEnTeteAsync(geste, origine, numeroAvoir, null, ct);
        int source, client;
        DateTime? creee;
        await using (var r = await geste.LireAsync("""
            SELECT d.Id AS DMND_ID_DMND, f.FACTU_ID_CLIEN, f.FACTU_DATE_CREATION FROM v2.FACTURE AS f JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
            WHERE f.FACTU_NUMERO_FACTURE = @n
            """, ct, new SqlParameter("@n", origine)))
        {
            await r.ReadAsync(ct);
            (source, client, creee) = (r.GetInt32(0), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), FormeLigne.DateDe(r, "FACTU_DATE_CREATION"));
        }
        // Les colonnes que RIG v2 laisse à leur DEFAULT (EXPRIMER.sql), que la base V3 ne recopie pas.
        if ((await EditionsV2.ColonnesAsync(geste, "v2.EXPRIMER", ct)).Count > 0)
            await geste.EcrireAsync("""
                INSERT INTO v2.EXPRIMER (X_EXPRM_ID_CLIEN, X_EXPRM_ID_DMND, X_EXPRM_DESIGNATION, X_EXPRM_LOCALITE_POSTALE, X_EXPRM_CATEGORIE_CLIENT, X_EXPRM_TYPE_ADRESSE)
                VALUES (@c, @d, '', '', 'COMPTE', 'P')
                """, ct, new SqlParameter("@c", client), new SqlParameter("@d", idDemande));

        var ligne = await LigneFactureAsync(geste, source, ct);
        if (ligne is null)
        {
            if (await GestesGestionCommerciale.DestinataireFactureAsync(geste, client, creee, ct) is not { } destinataire)
                return "Sans ligne d'édition : le client n'a pas d'adresse par défaut.";
            await GestesGestionCommerciale.LigneEditionFactureAsync(geste, source, destinataire, ct);
            ligne = await LigneFactureAsync(geste, source, ct);
        }
        var (idDestinataire, destination, diagnostic, regle, nombreModifiable) = ligne!.Value;
        var valeurs = new Dictionary<string, object?>
        {
            ["LGEDT_DESTINATION_PHYSIQUE"] = destination, ["LGEDT_NUM_DIAGNOSTIQUE"] = diagnostic, ["LGEDT_REGLE_DESTINATAIRE"] = regle,
            ["LGEDT_NOMBRE_MODIF"] = nombreModifiable, ["LGEDT_DATE_EDT"] = geste.Maintenant, ["LGEDT_PERSONNALISATION"] = null, ["LGEDT_SCEAU"] = null,
        };
        await GestesGestionCommerciale.LigneEditionFactureAsync(geste, idDemande, idDestinataire, ct, valeurs);
        return null;
    }

    /// <summary>La première ligne d'édition d'une facture (« like 'FACT%' », ModGeneral.bas:1549) : ce que celle de l'avoir en recopie.</summary>
    private static async Task<(int? Destinataire, string? Destination, int Diagnostic, string? Regle, bool NombreModifiable)?> LigneFactureAsync(GesteEnCours geste, int demande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) LGEDT_ID_INFDS, LGEDT_DESTINATION_PHYSIQUE, LGEDT_NUM_DIAGNOSTIQUE, LGEDT_REGLE_DESTINATAIRE, LGEDT_NOMBRE_MODIF FROM v2.LIGNE_EDITION
            WHERE LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC LIKE 'FACT%' ORDER BY CASE LGEDT_CODE_MODELE_DOC WHEN '{Modele}' THEN 0 ELSE 1 END, LGEDT_ID_LGEDT
            """, ct, new SqlParameter("@d", demande));
        if (!await r.ReadAsync(ct)) return null;
        return (r.IsDBNull(0) ? null : r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? 0 : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture),
            r.IsDBNull(3) ? null : r.GetString(3), !r.IsDBNull(4) && r.GetBoolean(4));
    }
}
