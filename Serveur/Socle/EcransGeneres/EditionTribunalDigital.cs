using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// DESTINER UNE EDITION EN ATTENTE AU TRIBUNAL DIGITAL (la case du panneau « Éditions », lot 29 du plan-9ec7f16d, 25/12/2026) : la ligne v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL que
/// l'envoi au portail attend (Echanges\TribunalDigitalDocuments.cs prend toute edition emise depuis plus d'une heure qui la porte).
///
/// SOURCE (RIG v2) : DemandeEdition.IEditionSetDestinataire (DemandeEdition.cs:4267-4345) puis SauveIEdition (:3974-3977) ; les deux refus d'OPE_TAB_LOT3._VerifierLot2 (:706-710) ;
/// l'identite du destinataire : DestinatairesEditionsLot2.cs:1270-1412 (une partie : son SIREN, sinon son nom ; un avocat : le SIREN de son cabinet ; un intervenant : jamais) et
/// :1533-1566 (le debiteur d'une procedure collective) ; le bit Tribunal (256) du mode d'envoi : _MAJModeEnvoi (:1281-1287). Les huit lignes de RIG_DEV : siren, edition, mode 256.
/// ECART NOMME : depuis novembre 2026, RIG v2 demande D'ABORD a un second annuaire (l'API avocats d'Infogreffe, par CNBF, colonnes DETD_CNBF et DETD_IS_TD_CNBF) ; la version de reference
/// (31/08/2026) ne le fait pas : un avocat joignable par son seul CNBF n'est pas trouve ici.
/// </summary>
internal static class EditionTribunalDigital
{
    /// <summary>OPE_TAB_LOT3.cs:706-710.</summary>
    internal const string SansIdentite = "Vous ne pouvez pas envoyer ce document au tribunal digital. Le siren ou l'idenum n'est pas renseigné.",
        SansNature = "Vous ne pouvez pas envoyer ce document au tribunal digital sans spécifier la nature.";

    private const int BitTribunal = 256;

    /// <summary>Cherche le compte d'un destinataire ; null : l'annuaire n'est pas branche.</summary>
    internal delegate Task<CompteTribunalDigital> Chercher(DestinataireAnnuaire destinataire, CancellationToken ct);

    /// <summary>Ce qu'un changement de la case ou de la nature ecrira ; <paramref name="Compte"/> null et <paramref name="Coche"/> vrai : seule la nature change.</summary>
    internal sealed record Prevu(bool Coche, CompteTribunalDigital? Compte, string? Nature);

    /// <summary>Les controles, avant toute ecriture : le motif d'un refus, ou ce qui sera ecrit (null : rien ne change).</summary>
    internal static async Task<(Prevu? Prevu, string? Refus)> ControlerAsync(GesteEnCours geste, int id, string document, bool avant, bool? voulu, string? nature, Chercher? annuaire, CancellationToken ct)
    {
        var coche = voulu ?? avant;
        string ancienne, code, valeur;
        await using (var r = await geste.LireAsync("SELECT DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return (null, null);
            string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();
            (ancienne, code, valeur) = (T(0), T(1), T(2));
        }
        var retenue = nature?.Trim() ?? ancienne;
        if (coche == avant && retenue == ancienne) return (null, null);
        if (!coche)
        {
            if (avant && await UnAsync(geste, "SELECT COUNT(*) FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL WHERE DETD_ID_DMNED = @v AND DETD_ID_TDE IS NOT NULL", id, ct)) return (null, $"L'édition « {document} » est déjà partie au Tribunal digital.");
            return (new Prevu(false, null, retenue == ancienne ? null : retenue), null);
        }
        if (!avant && annuaire is null) return (null, TribunalDigitalEdition.SansAnnuaire);
        if (retenue.Length == 0) return (null, SansNature);
        if (retenue != ancienne && !await UnAsync(geste, "SELECT COUNT(*) FROM v2.TRIBUNAL_DIGITAL_NATURE_DOC WHERE TRDNC_VALEUR = @v", retenue, ct)) return (null, $"« {retenue} » n'est pas une nature de document du Tribunal digital.");
        if (avant) return (new Prevu(true, null, retenue), null);
        if (await DestinataireAsync(geste, code, valeur, ct) is not { } destinataire) return (null, SansIdentite);
        var compte = await annuaire!(destinataire, ct);
        return compte.Motif is { } motif ? (null, motif) : (new Prevu(true, compte, retenue == ancienne ? null : retenue), null);
    }

    internal static async Task EcrireAsync(GesteEnCours geste, int id, Prevu p, HashSet<string> colonnesEdition, CancellationToken ct)
    {
        if (!p.Coche) await geste.EcrireAsync("DELETE FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL WHERE DETD_ID_DMNED = @id AND DETD_ID_TDE IS NULL", ct, new SqlParameter("@id", id));
        else if (p.Compte is { } compte)
            await geste.InsererAsync("v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL", "DETD_ID_DETD", new Dictionary<string, object?> { ["DETD_SIREN"] = compte.Siren, ["DETD_IDENUM_ID"] = compte.Idenum, ["DETD_ID_DMNED"] = id }, ct);
        if (p.Nature is { } nature)
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_TRIBUNAL_DIGITAL_NATURE_DOC = @n WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@n", nature.Length == 0 ? DBNull.Value : nature), new SqlParameter("@id", id));
        if (colonnesEdition.Contains("DMNED_MODE_ENVOI") && (!p.Coche || p.Compte is not null))
            await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET DMNED_MODE_ENVOI = CASE WHEN ISNULL(DMNED_MODE_ENVOI, 0) < 0 THEN 0 ELSE ISNULL(DMNED_MODE_ENVOI, 0) END {(p.Coche ? "| " : "& ~")}{BitTribunal.ToString(CultureInfo.InvariantCulture)} WHERE DMNED_ID_DMNED = @id",
                ct, new SqlParameter("@id", id));
    }

    /// <summary>Le destinataire « PART_D », « PART_POD », « PART_AVF », « PC »... d'une edition, tel que RIG v2 le presente a l'annuaire ; null : ni SIREN ni nom.</summary>
    internal static async Task<DestinataireAnnuaire?> DestinataireAsync(GesteEnCours geste, string code, string valeur, CancellationToken ct)
    {
        if (valeur.Length == 0 || code.StartsWith("PART_", StringComparison.Ordinal) && code.EndsWith('I')) return null;
        string? sql = code switch
        {
            "PC" => """
                SELECT TOP (1) ISNULL(d.Siren, n.Siren), '', NULL, '', '' FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.PRCLL_ID_DSRCS LEFT JOIN rcs.NonInscrit AS n ON n.Id = p.PRCLL_ID_NINSC
                WHERE p.PRCLL_NUMERO_SOURCE = @v
                """,
            _ when !code.StartsWith("PART_", StringComparison.Ordinal) => null,
            _ when int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out _) => "SELECT MNDTR_SIREN, '', NULL, MNDTR_TELEPHONE, MNDTR_ADRESSE_MAIL FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @v",
            _ => "SELECT TOP (1) PRT_SIREN, PRT_DESIGNATION, PRT_DATE_NAISSANCE, PRT_TELEPHONE, PRT_ADRESSE_MAIL FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v ORDER BY PRT_ID_PRT",
        };
        if (sql is null) return null;
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return null;
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        var lu = new DestinataireAnnuaire(T(0), T(0).Length > 0 ? "" : T(1), "", r.IsDBNull(2) ? null : r.GetDateTime(2), T(3), T(4));
        return lu.Siren.Length + lu.Nom.Length == 0 ? null : lu;
    }

    /// <summary>Les natures que l'agent peut donner (ULT_COMBO_TRIBUNAL_DIGITAL_NATURE_DOC : les utilisables en saisie, par libelle) ; vide si la base n'a pas la table.</summary>
    internal static async Task<NatureTribunalDigital[]> NaturesAsync(LecteurEditionsAttente.BaseLue baseGreffe, CancellationToken ct)
    {
        if (Convert.ToInt32(await baseGreffe.ValeurAsync("SELECT COUNT(*) FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'v2.TRIBUNAL_DIGITAL_NATURE_DOC') AND c.name IN (N'TRDNC_VALEUR', N'TRDNC_LIBELLE', N'TRDNC_UTILISABLE_SAISIE')", ct), CultureInfo.InvariantCulture) != 3) return [];
        var natures = new List<NatureTribunalDigital>();
        await using var r = await baseGreffe.LireAsync("SELECT TRDNC_VALEUR, ISNULL(TRDNC_LIBELLE, '') FROM v2.TRIBUNAL_DIGITAL_NATURE_DOC WHERE TRDNC_UTILISABLE_SAISIE = 1 ORDER BY TRDNC_LIBELLE", ct);
        while (await r.ReadAsync(ct)) natures.Add(new(r.GetString(0).Trim(), r.GetString(1).Trim()));
        return [.. natures];
    }

    private static async Task<bool> UnAsync(GesteEnCours geste, string sql, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }
}
