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
/// DEUX ANNUAIRES depuis RIG v2 2026.6.5 (lot 40 du plan-9ec7f16d) : les avocats par leur numero CNBF d'abord (Echanges\AnnuaireCnbf.cs), puis IDENUM. DETD_CNBF et DETD_IS_TD_CNBF disent ce que le
/// premier a repondu (DemandeEdition._RenseigneCnbf) ; un avocat sans SIREN ni IDENUM reste refuse, meme joignable par son CNBF, comme dans RIG v2 (OPE_TAB_LOT3.cs:706).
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
        string ancienne, code, valeur, designation;
        await using (var r = await geste.LireAsync("SELECT DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE, DMNED_DESIGNATION_DESTINATAIRE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return (null, null);
            string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();
            (ancienne, code, valeur, designation) = (T(0), T(1), T(2), T(3));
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
        if (await DestinataireAsync(geste, code, valeur, designation, ct) is not { } destinataire) return (null, SansIdentite);
        var compte = await annuaire!(destinataire, ct);
        return compte.Motif is { } motif ? (null, motif) : (new Prevu(true, compte, retenue == ancienne ? null : retenue), null);
    }

    internal static async Task EcrireAsync(GesteEnCours geste, int id, Prevu p, HashSet<string> colonnesEdition, CancellationToken ct)
    {
        if (!p.Coche) await geste.EcrireAsync("DELETE FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL WHERE DETD_ID_DMNED = @id AND DETD_ID_TDE IS NULL", ct, new SqlParameter("@id", id));
        else if (p.Compte is { } compte)
        {
            var ligne = new Dictionary<string, object?> { ["DETD_SIREN"] = compte.Siren, ["DETD_IDENUM_ID"] = compte.Idenum, ["DETD_ID_DMNED"] = id };
            // Une base reprise d'un RIG v2 d'avant la 2026.6.5 n'a pas ces deux colonnes.
            if (compte.Cnbf is not null && (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL", ct)).IsSupersetOf(["DETD_CNBF", "DETD_IS_TD_CNBF"]))
                (ligne["DETD_CNBF"], ligne["DETD_IS_TD_CNBF"]) = (compte.Cnbf, compte.ParCnbf);
            await geste.InsererAsync("v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL", "DETD_ID_DETD", ligne, ct);
        }
        if (p.Nature is { } nature)
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_TRIBUNAL_DIGITAL_NATURE_DOC = @n WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@n", nature.Length == 0 ? DBNull.Value : nature), new SqlParameter("@id", id));
        if (colonnesEdition.Contains("DMNED_MODE_ENVOI") && (!p.Coche || p.Compte is not null))
            await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET DMNED_MODE_ENVOI = CASE WHEN ISNULL(DMNED_MODE_ENVOI, 0) < 0 THEN 0 ELSE ISNULL(DMNED_MODE_ENVOI, 0) END {(p.Coche ? "| " : "& ~")}{BitTribunal.ToString(CultureInfo.InvariantCulture)} WHERE DMNED_ID_DMNED = @id",
                ct, new SqlParameter("@id", id));
    }

    /// <summary>Le destinataire d'une edition, tel que RIG v2 le presente a l'annuaire : une partie, un avocat ou le debiteur d'une procedure, par son code (« PART_D », « PART_AVF », « PC ») ;
    /// sans code (la plupart des courriers judiciaires), par son numero source. Un numero nu sans code peut etre celui d'un client : il n'est pris pour un avocat que si l'edition porte
    /// son nom, sinon un document confidentiel partirait chez un autre. Null : ni SIREN ni nom.</summary>
    internal static async Task<DestinataireAnnuaire?> DestinataireAsync(GesteEnCours geste, string code, string valeur, string designation, CancellationToken ct)
    {
        const string Partie = "SELECT 1 AS Rang, PRT_SIREN AS Siren, PRT_DESIGNATION AS Nom, PRT_DATE_NAISSANCE AS Naissance, PRT_TELEPHONE AS Telephone, PRT_ADRESSE_MAIL AS Courriel, '' AS Cnbf FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v AND PRT_QUALIF_PARTIE NOT LIKE 'I%'",
            Procedure = """
                SELECT 2 AS Rang, ISNULL(d.Siren, n.Siren) AS Siren, '' AS Nom, CONVERT(datetime, NULL) AS Naissance, '' AS Telephone, '' AS Courriel, '' AS Cnbf
                FROM pcol.ProcedureCollective AS p LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs' LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = p.IdDossier WHERE p.NumeroSource = @v
                """;
        string Avocat(string cle) => $"SELECT 3 AS Rang, MNDTR_SIREN AS Siren, '' AS Nom, CONVERT(datetime, NULL) AS Naissance, MNDTR_TELEPHONE AS Telephone, MNDTR_ADRESSE_MAIL AS Courriel, MNDTR_NUMERO_CNBF AS Cnbf FROM v2.MANDATAIRE WHERE {cle} = @v";
        var deLaPartie = code.StartsWith("PART_", StringComparison.Ordinal);
        if (valeur.Length == 0 || deLaPartie && code.EndsWith('I')) return null;
        var numero = int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out _);
        var sql = numero && deLaPartie ? Avocat("MNDTR_ID_MNDTR")
            : numero && code.Length == 0 ? Avocat("MNDTR_ID_MNDTR") + " AND MNDTR_NOM <> '' AND CHARINDEX(RTRIM(MNDTR_NOM), @d) > 0"
            : numero ? null : deLaPartie ? Partie : code == "PC" ? Procedure : code.Length == 0 ? $"{Partie} UNION ALL {Procedure} UNION ALL {Avocat("MNDTR_NUMERO_SOURCE")} ORDER BY Rang" : null;
        if (sql is null) return null;
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur), new SqlParameter("@d", designation));
        if (!await r.ReadAsync(ct)) return null;
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        var lu = new DestinataireAnnuaire(T(1), T(1).Length > 0 ? "" : T(2), "", r.IsDBNull(3) ? null : r.GetDateTime(3), T(4), T(5)) { Cnbf = T(6), Designation = designation };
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
