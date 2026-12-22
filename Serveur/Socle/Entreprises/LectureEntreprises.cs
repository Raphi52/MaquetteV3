using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Entreprises;

/// <summary>
/// TRA-015 : LIRE une entreprise du greffe et ce qui la cite, dans la base V3 du greffe (lot 10 du plan « Reconstruction de RIG —
/// phase 3 »). L'entreprise est la fiche partagée rec.Entreprise (ENTREPRISE de RIG v2, REC-012), ses dossiers rec.DossierRcs
/// (DOSSIER_RCS, IdEntreprise = DSSRC_ID_RPRTR) ; ce qui la cite ailleurs est resté dans sa copie telle quelle (v2.PROCEDURE_COLLECTIVE,
/// v2.PREVENTION, v2.PARTIE, v2.DEBITEUR_END, v2.NON_INSCRIT...). Une table v2.* absente de la base (greffe dont le transfert ne l'a pas
/// copiée) compte pour zéro : elle n'est ni lue ni écrite (<see cref="TableV2Async"/>).
///
/// SOURCES (RIG v2) : la recherche de l'entreprise des processus RCS_RAPP et RCS_DISS (ULT 1RC_ENDSNI « Recherche entreprise dossier et
/// ni ») ; la règle « dissociable » de ULT_G0DISS.cls / ULT_DISS_VERIF.cls (au moins deux dossiers, deux non-inscrits ou un dossier et un
/// non-inscrit) ; une personne physique est un dossier de type A1 ou A2 (ULT_RAPP_VERIF.cls, Verification).
/// </summary>
public static class LectureEntreprises
{
    /// <summary>Le plafond de la recherche.</summary>
    public const int Plafond = 200;

    /// <summary>Le dossier radié : DSSRC_ETAT_DOSSIER = « 5 » (ULT_RAPP_VERIF.cls).</summary>
    public const string EtatRadie = "5";

    /// <summary>Les types d'un dossier de personne physique (ULT_RAPP_VERIF.cls : « A1 » ou « A2 »).</summary>
    public static bool EstPersonnePhysique(string? typeRcs) => typeRcs?.Trim() is "A1" or "A2";

    /// <summary>Les entreprises dont la dénomination, le nom, le prénom, le sigle, le SIREN ou le numéro de gestion d'un dossier contient
    /// CHAQUE mot de <paramref name="texte"/> ; vide : aucune (on ne liste pas tout le registre).</summary>
    public static async Task<EntrepriseTrouvee[]> RechercherAsync(SqlConnection cn, string? texte, CancellationToken ct)
    {
        var mots = (texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToArray();
        if (mots.Length == 0) return [];
        var filtres = string.Join(" AND ", mots.Select((_, i) => $"""
            (e.Denomination LIKE @m{i} OR e.Patronyme LIKE @m{i} OR e.Prenom LIKE @m{i} OR e.Sigle LIKE @m{i} OR e.Siren LIKE @m{i}
             OR EXISTS (SELECT 1 FROM rec.DossierRcs AS d WHERE d.IdEntreprise = e.Id AND d.NumeroGestion LIKE @m{i}))
            """));
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) e.Id, e.Denomination, e.Civilite, e.Siren
            FROM rec.Entreprise AS e WHERE {filtres}
            ORDER BY e.Denomination, e.Id;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@plafond", SqlDbType.Int) { Value = Plafond });
        for (var i = 0; i < mots.Length; i++)
            cmd.Parameters.Add(new SqlParameter($"@m{i}", SqlDbType.VarChar, 520) { Value = "%" + Echapper(mots[i]) + "%" });
        var lues = new List<(int Id, string Denomination, string Civilite, string? Siren)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                lues.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.IsDBNull(3) ? null : r.GetString(3).Trim()));
        var dossiers = await DossiersAsync(cn, null, [.. lues.Select(l => l.Id)], ct);
        return [.. lues.Select(l => new EntrepriseTrouvee(l.Id, l.Denomination, l.Civilite, l.Siren,
            dossiers.TryGetValue(l.Id, out var d) ? [.. d] : []))];
    }

    /// <summary>La fiche de l'entreprise <paramref name="id"/>, dans la transaction <paramref name="tx"/> s'il y en a une ; null si elle
    /// n'existe pas.</summary>
    public static async Task<FicheEntreprise?> FicheAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Id, Civilite, Denomination, Patronyme, Prenom, NomUsage, Sigle, Siren, FormeJuridique, CodeNaf
            FROM rec.Entreprise WHERE Id = @id;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        string civilite, denomination;
        string?[] autres;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            civilite = r.GetString(1).Trim();
            denomination = r.GetString(2).Trim();
            autres = [.. Enumerable.Range(3, 7).Select(i => r.IsDBNull(i) ? null : r.GetString(i).Trim())];
        }
        var dossiers = (await DossiersAsync(cn, tx, [id], ct)).TryGetValue(id, out var d) ? d.ToArray() : [];
        var citations = new CitationsEntreprise(
            await CompterAsync(cn, tx, "PROCEDURE_COLLECTIVE", "PRCLL_ID_RPRTR", id, ct),
            await CompterAsync(cn, tx, "PREVENTION", "PREVE_ID_RPRTR", id, ct),
            await CompterAsync(cn, tx, "PARTIE", "PRT_ID_RPRTR", id, ct),
            await CompterAsync(cn, tx, "DEBITEUR_END", "DBEND_ID_RPRTR", id, ct),
            await CompterAsync(cn, tx, "NON_INSCRIT", "NINSC_ID_RPRTR", id, ct));
        // ULT_G0DISS.cls : deux dossiers, deux non-inscrits, ou un dossier et un non-inscrit.
        var dissociable = dossiers.Length + citations.NonInscrits >= 2;
        return new FicheEntreprise(id, civilite, denomination, autres[0], autres[1], autres[2], autres[3], autres[4], autres[5], autres[6],
            dossiers, citations, dissociable);
    }

    /// <summary>Le dossier <paramref name="idDossier"/> et l'entreprise qu'il porte ; null s'il n'existe pas.</summary>
    internal static async Task<(DossierDeLEntreprise Dossier, int? IdEntreprise)?> DossierAsync(SqlConnection cn, SqlTransaction? tx, int idDossier,
                                                                                               CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Id, NumeroGestion, TypeRcs, EtatDossier, IdEntreprise FROM rec.DossierRcs WHERE Id = @id;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idDossier });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (Dossier(r), r.IsDBNull(4) ? null : r.GetInt32(4));
    }

    /// <summary>Les dossiers de chaque entreprise de <paramref name="ids"/>, par numéro de gestion.</summary>
    internal static async Task<Dictionary<int, List<DossierDeLEntreprise>>> DossiersAsync(SqlConnection cn, SqlTransaction? tx, int[] ids,
                                                                                          CancellationToken ct)
    {
        var parEntreprise = new Dictionary<int, List<DossierDeLEntreprise>>();
        if (ids.Length == 0) return parEntreprise;
        await using var cmd = new SqlCommand($"""
            SELECT Id, NumeroGestion, TypeRcs, EtatDossier, IdEntreprise FROM rec.DossierRcs
            WHERE IdEntreprise IN ({string.Join(",", ids.Select((_, i) => $"@e{i}"))}) ORDER BY NumeroGestion, Id;
            """, cn, tx);
        for (var i = 0; i < ids.Length; i++) cmd.Parameters.Add(new SqlParameter($"@e{i}", SqlDbType.Int) { Value = ids[i] });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var e = r.GetInt32(4);
            if (!parEntreprise.TryGetValue(e, out var liste)) parEntreprise[e] = liste = [];
            liste.Add(Dossier(r));
        }
        return parEntreprise;
    }

    /// <summary>La table <c>v2.<paramref name="table"/></c> existe-t-elle dans la base du greffe ?</summary>
    internal static async Task<bool> TableV2Async(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t, N'U');", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 300) { Value = "v2." + table });
        return await cmd.ExecuteScalarAsync(ct) is int;
    }

    /// <summary>Le nombre de lignes de <c>v2.<paramref name="table"/></c> dont <paramref name="colonne"/> vaut <paramref name="id"/> ;
    /// zéro sans la table.</summary>
    internal static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne, int id, CancellationToken ct)
    {
        if (!await TableV2Async(cn, tx, table, ct)) return 0;
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM v2.[{table}] WHERE [{colonne}] = @id;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static DossierDeLEntreprise Dossier(SqlDataReader r)
    {
        var type = r.IsDBNull(2) ? null : r.GetString(2).Trim();
        var etat = r.IsDBNull(3) ? null : r.GetString(3).Trim();
        return new DossierDeLEntreprise(r.GetInt32(0), r.GetString(1).Trim(), type, etat, etat == EtatRadie, EstPersonnePhysique(type));
    }

    /// <summary>Un mot cherché tel quel : ses caractères joker de LIKE ne jouent pas.</summary>
    private static string Echapper(string mot) => mot.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal)
                                                     .Replace("_", "[_]", StringComparison.Ordinal);
}
