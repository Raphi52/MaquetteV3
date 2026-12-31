using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES PIECES NUMERISEES D'UNE AFFAIRE, ENVOYEES AVEC SA MODIFICATION (lot 38 du plan-9ec7f16d, 25/12/2026) : dans RIG v2, l'agent ouvre la GED depuis le tableau des editions (« Autres documents ») et y
/// prend une piece deja archivee (la requete, la declaration de cessation des paiements), qu'il adresse au procureur, au mandataire, au dirigeant. Mesure dans RIG_DEV : 2 341 des 14 318 demandes MPC
/// validees depuis 2025 (16 %), dont 1 135 n'ont RIEN d'autre. La V3 ne savait envoyer que ce qu'elle fabrique.
/// CE QUI S'ECRIT, comme RIG v2 : une edition par destinataire, EMISSION_SIMPLE, source VIDIGED_INDEX = la piece, son libelle, type de destinataire « LIBRE », imprimee sur papier, non imprimee au coffre
/// (nature COURRIER). Rien n'est envoye par ce geste.
/// </summary>
internal static class PiecesAffaireV2
{
    internal const string ChampPieces = "Pièces numérisées de l'affaire", ChampAEnvoyer = "Pièces à envoyer";

    internal static readonly string Clef = GesteEcran.Cle(CourrierJudiciairePcV2.Section, ChampAEnvoyer);

    /// <summary>Une piece retenue et ses destinataires.</summary>
    internal sealed record Envoi(int Id, string Libelle, bool DeLInstance, IReadOnlyList<EditionsEvenementV2.Destinataire> Destinataires);

    /// <summary>L'affaire : son instance et sa procedure (ou sa prevention), l'une ou l'autre absente.</summary>
    internal sealed record Affaire(int? Instance, int? Pc, int? Prevention);

    // Une piece est rangee sous son entite (VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE) ; celles de la procedure se montrent aussi depuis une de ses instances.
    private const string Siennes = """
        FROM v2.VIDIGED_INDEX AS g WHERE ISNULL(g.VGIDX_ETAT, 'V') <> 'S' AND ((g.VGIDX_TYPE_ENTITE = 'INSTANCE' AND (g.VGIDX_ID_ENTITE = @i OR g.VGIDX_ID_ENTITE IN (SELECT Id FROM pcol.Instance WHERE @i IS NULL AND (IdProcedure = @p OR IdPrevention = @r))))
            OR (g.VGIDX_TYPE_ENTITE = 'PROCEDURE_COLLECTIVE' AND g.VGIDX_ID_ENTITE = @p) OR (g.VGIDX_TYPE_ENTITE = 'PREVENTION' AND g.VGIDX_ID_ENTITE = @r))
        """;

    private static SqlParameter[] Parametres(Affaire a) =>
        [new("@i", System.Data.SqlDbType.Int) { Value = (object?)a.Instance ?? DBNull.Value }, new("@p", System.Data.SqlDbType.Int) { Value = (object?)a.Pc ?? DBNull.Value },
         new("@r", System.Data.SqlDbType.Int) { Value = (object?)a.Prevention ?? DBNull.Value }];

    private static async Task<bool> PresenteAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COL_LENGTH(N'v2.VIDIGED_INDEX', N'VGIDX_ID_ENTITE') + COL_LENGTH(N'v2.VIDIGED_INDEX', N'VGIDX_ETAT') + COL_LENGTH(N'v2.VIDIGED_INDEX', N'VGIDX_TYPE_ENTITE') + COL_LENGTH(N'pcol.Instance', N'IdProcedure') + COL_LENGTH(N'pcol.Instance', N'IdPrevention')", cn, tx);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    /// <summary>L'affaire d'une instance : elle, et sa procedure ou sa prevention.</summary>
    internal static async Task<Affaire> DeLInstanceAsync(SqlConnection cn, SqlTransaction? tx, int instance, CancellationToken ct)
    {
        if (!await PresenteAsync(cn, tx, ct)) return new(instance, null, null);
        await using var cmd = new SqlCommand("SELECT IdProcedure AS INSTN_ID_PRCLL, IdPrevention AS INSTN_ID_PREVE FROM pcol.Instance WHERE Id = @i", cn, tx);
        cmd.Parameters.AddWithValue("@i", instance);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(instance, r[0] as int?, r[1] as int?) : new(instance, null, null);
    }

    /// <summary>Le tableau de la fiche : les pieces de l'affaire, la plus recente d'abord (200 au plus) -- son n°, son libelle, sa nature, sa date.</summary>
    internal static async Task<string[][]> LignesAsync(SqlConnection cn, Affaire a, CancellationToken ct)
    {
        if (!await PresenteAsync(cn, null, ct)) return [];
        var sql = $"SELECT TOP (200) g.VGIDX_ID_VGIDX, ISNULL(g.VGIDX_LIBELLE, '') AS Libelle, ISNULL(g.VGIDX_NATURE_DOC, '') AS Nature, g.VGIDX_DATE_RECEPTION AS Recue {Siennes} ORDER BY g.VGIDX_DATE_RECEPTION DESC, g.VGIDX_ID_VGIDX DESC";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddRange(Parametres(a));
        var lignes = new List<string[]>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lignes.Add([r.GetInt32(0).ToString(CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Nature"), FormeLigne.Date(FormeLigne.DateDe(r, "Recue"))]);
        return [.. lignes];
    }

    /// <summary>« n° de la pièce ; destinataire ; destinataire », une piece par ligne : chaque piece est de l'affaire, chaque destinataire de sa liste (sans destinataire, ou « DI » : le document
    /// interne). Sinon le refus, le champ en rouge. Tout se controle avant la premiere ecriture.</summary>
    internal static async Task<(List<Envoi>? Envois, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, Affaire a, Func<Task<List<EditionsEvenementV2.Destinataire>>> liste, string deQuoi, CancellationToken ct)
    {
        static (List<Envoi>?, IssueGeste?) Rouge(string message) => (null, IssueGeste.Refuser(message, [IssueGeste.Champ(CourrierJudiciairePcV2.Section, ChampAEnvoyer, message)]));
        var envois = new List<Envoi>();
        List<EditionsEvenementV2.Destinataire>? lue = null;
        foreach (var ligne in (geste.Valeur(CourrierJudiciairePcV2.Section, ChampAEnvoyer) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var morceaux = ligne.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (morceaux.Length == 0 || !int.TryParse(morceaux[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return Rouge($"« {ChampAEnvoyer} » : la ligne « {ligne} » est illisible -- le n° d'une pièce du tableau, puis ses destinataires (« 253177 ; MDJ ; INST_PROC »).");
            string? libelle = null;
            var deLInstance = false;
            if (await PresenteAsync(geste.Base, geste.Transaction, ct))
                await using (var r = await geste.LireAsync($"SELECT ISNULL(g.VGIDX_LIBELLE, '') AS Libelle, g.VGIDX_TYPE_ENTITE AS Entite {Siennes} AND g.VGIDX_ID_VGIDX = @g", ct, [.. Parametres(a), new SqlParameter("@g", id)]))
                    if (await r.ReadAsync(ct)) (libelle, deLInstance) = (FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Entite") == "INSTANCE");
            if (libelle is null) return Rouge($"« {ChampAEnvoyer} » : la pièce n° {id} n'est pas une pièce numérisée {deQuoi}.");
            var (retenus, refus) = morceaux.Length == 1 ? ([new() { ParDefaut = "1" }], null) : DepotsInstanceV2.Retenir(lue ??= await liste(), string.Join('\n', morceaux.Skip(1)), deQuoi);
            if (retenus is null) return Rouge(refus!);
            envois.Add(new(id, libelle, deLInstance, retenus));
        }
        return (envois, null);
    }

    /// <summary>Ecrit les editions des pieces sur la demande ; <paramref name="numeros"/> : « role repertoire » de l'instance, pour ses pieces ; une piece de la procedure n'en a pas (RIG_DEV : 3 655 et 910). Rend la precision du message.</summary>
    internal static async Task<string> EcrireAsync(GesteEnCours geste, int idDemande, string? numeros, IReadOnlyList<Envoi> envois, CancellationToken ct)
    {
        static object? Nul(string s) => s.Length == 0 ? null : s;
        foreach (var p in envois)
            foreach (var d in p.Destinataires)
            {
                var coffre = d.NomCoffre.Length > 0;
                await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(p.Libelle, "EMISSION_SIMPLE"), p.Libelle, "VIDIGED_INDEX", p.Id.ToString(CultureInfo.InvariantCulture), null, null, ct,
                    new Dictionary<string, object?>
                    {
                        ["DMNED_IMPRESSION"] = !coffre, ["DMNED_TYPE_DESTINATAIRE"] = "LIBRE", ["DMNED_LIBELLE_SOURCE"] = p.Libelle, ["DMNED_LES_NUMEROS"] = p.DeLInstance ? numeros : null, ["DMNED_RECTO_VERSO"] = true,
                        ["DMNED_CODE_ENTITE_DESTINATAIRE"] = Nul(d.Code), ["DMNED_VALEUR_ID_DESTINATAIRE"] = Nul(d.Valeur), ["DMNED_DESIGNATION_DESTINATAIRE"] = d.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : d.Libelle,
                        ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = Nul(d.Adresse), ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = Nul(d.Email), ["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference,
                        ["DMNED_NOM_COFFRE_FORT"] = Nul(d.NomCoffre), ["DMNED_ENVOI_AU_COFFRE"] = coffre, ["DMNED_CODE_CFECP"] = coffre ? EditionsEvenementV2.NatureCoffreParDefaut : null,
                    });
            }
        var n = envois.Sum(p => p.Destinataires.Count);
        return $"{envois.Count} pièce{(envois.Count > 1 ? "s" : "")} numérisée{(envois.Count > 1 ? "s" : "")} de l'affaire dans la liste des éditions ({n} destinataire{(n > 1 ? "s" : "")})";
    }
}
