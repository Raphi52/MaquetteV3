using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Entreprises;

/// <summary>
/// TRA-015 : LIRE une entreprise du greffe et ce qui la cite, dans la base V3 du greffe (lot 10 du plan « Reconstruction de RIG —
/// phase 3 »). L'entreprise est une PERSONNE (rcs.Personne ; ENTREPRISE de RIG v2, RCS-004), montrée sous son identité courante
/// (rcs.Identite) : le numéro rendu est celui de cette identité, et un ancien numéro de la même personne y mène aussi. Ses dossiers sont
/// ceux qui visent l'une de ses identités (rcs.Dossier). Ce qui la cite ailleurs est resté dans sa copie telle quelle
/// (pcol.ProcedureCollective, v2.PREVENTION) ou vise l'une de ses identités (pcol.Partie, rcs.PartieSurete, rcs.NonInscrit...), au nom de sa date : on compte donc toutes les
/// identités de la personne (PersonnesRcs.MemePersonne). Une table v2.* absente de la base (greffe dont le transfert ne l'a pas copiée)
/// compte pour zéro : elle n'est ni lue ni écrite (<see cref="TableV2Async"/>).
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
    /// CHAQUE mot de <paramref name="texte"/> ; vide : aucune (on ne liste pas tout le registre). Une personne connue par sa seule fonction
    /// (un dirigeant, un conjoint) n'est pas une entreprise.</summary>
    public static async Task<EntrepriseTrouvee[]> RechercherAsync(SqlConnection cn, string? texte, CancellationToken ct)
    {
        var mots = (texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToArray();
        if (mots.Length == 0) return [];
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) e.Id, {Nommee}, ISNULL(e.Civilite, ''), e.SirenDeclare
            FROM rcs.Identite AS e JOIN rcs.Personne AS p ON p.Id = e.IdPersonne AND p.EstEntreprise = 1 WHERE e.EstCourante = 1 AND {string.Join(" AND ", mots.Select((_, i) => Contient($"@m{i}")))}
            ORDER BY {Nommee}, e.Id;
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

    /// <summary>Le nom à montrer d'une identité « e » : sa dénomination (RIG v2 y écrivait aussi le nom d'une personne physique), sinon son
    /// nom et son prénom.</summary>
    internal const string Nommee = "COALESCE(e.Denomination, CONCAT_WS(' ', e.Patronyme, e.Prenom))";

    /// <summary>La personne de l'identité courante « e » porte le mot <paramref name="mot"/> (un paramètre) : dans son nom, son prénom, son
    /// sigle, son SIREN, ou le numéro de gestion d'un de ses dossiers.</summary>
    internal static string Contient(string mot)
        => $"""
            (e.Denomination LIKE {mot} OR e.Patronyme LIKE {mot} OR e.Prenom LIKE {mot} OR e.Sigle LIKE {mot} OR e.SirenDeclare LIKE {mot}
             OR EXISTS (SELECT 1 FROM rcs.Dossier AS d JOIN rcs.Identite AS di ON di.Id = d.IdIdentite WHERE di.IdPersonne = e.IdPersonne AND d.Genre = 'Rcs' AND d.NumeroGestion LIKE {mot}))
            """;

    /// <summary>La fiche de l'entreprise que désigne <paramref name="id"/> (l'une de ses identités), dans la transaction
    /// <paramref name="tx"/> s'il y en a une ; null si elle n'existe pas.</summary>
    public static async Task<FicheEntreprise?> FicheAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT e.Id, ISNULL(e.Civilite, ''), COALESCE(e.Denomination, CONCAT_WS(' ', e.Patronyme, e.Prenom)), e.Patronyme, e.Prenom, e.NomUsage, e.Sigle,
                   e.SirenDeclare, e.FormeJuridique, e.CodeNaf
            FROM rcs.Identite AS i JOIN rcs.Identite AS e ON e.IdPersonne = i.IdPersonne AND e.EstCourante = 1 WHERE i.Id = @id;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        string civilite, denomination;
        string?[] autres;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetInt32(0);
            civilite = r.GetString(1).Trim();
            denomination = r.GetString(2).Trim();
            autres = [.. Enumerable.Range(3, 7).Select(i => r.IsDBNull(i) ? null : r.GetString(i).Trim())];
        }
        var dossiers = (await DossiersAsync(cn, tx, [id], ct)).TryGetValue(id, out var d) ? d.ToArray() : [];
        var citations = new CitationsEntreprise(
            await CompterIdentitesAsync(cn, tx, "pcol.ProcedureCollective WHERE 1 = 1", id, ct),
            await CompterAsync(cn, tx, "PREVENTION", "PREVE_ID_RPRTR", id, ct),
            await CompterIdentitesAsync(cn, tx, "pcol.Partie WHERE 1 = 1", id, ct),
            await CompterIdentitesAsync(cn, tx, "rcs.PartieSurete WHERE Qualite = N'Debiteur'", id, ct),
            await CompterNonInscritsAsync(cn, tx, id, ct));
        // ULT_G0DISS.cls : deux dossiers, deux non-inscrits, ou un dossier et un non-inscrit.
        var dissociable = dossiers.Length + citations.NonInscrits >= 2;
        return new FicheEntreprise(id, civilite, denomination, autres[0], autres[1], autres[2], autres[3], autres[4], autres[5], autres[6],
            dossiers, citations, dissociable);
    }

    /// <summary>Le dossier <paramref name="idDossier"/> et l'entreprise qu'il porte (son identité courante) ; null s'il n'existe pas.</summary>
    internal static async Task<(DossierDeLEntreprise Dossier, int? IdEntreprise)?> DossierAsync(SqlConnection cn, SqlTransaction? tx, int idDossier,
                                                                                               CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT d.Id, d.NumeroGestion, d.TypeRcs, d.EtatDossier, e.Id FROM rcs.Dossier AS d
            LEFT JOIN rcs.Identite AS i ON i.Id = d.IdIdentite LEFT JOIN rcs.Identite AS e ON e.IdPersonne = i.IdPersonne AND e.EstCourante = 1 WHERE d.Id = @id AND d.Genre = 'Rcs';
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idDossier });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (Dossier(r), r.IsDBNull(4) ? null : r.GetInt32(4));
    }

    /// <summary>Les dossiers de chaque entreprise de <paramref name="ids"/> (identités courantes), par numéro de gestion.</summary>
    internal static async Task<Dictionary<int, List<DossierDeLEntreprise>>> DossiersAsync(SqlConnection cn, SqlTransaction? tx, int[] ids,
                                                                                          CancellationToken ct)
    {
        var parEntreprise = new Dictionary<int, List<DossierDeLEntreprise>>();
        if (ids.Length == 0) return parEntreprise;
        await using var cmd = new SqlCommand($"""
            SELECT d.Id, d.NumeroGestion, d.TypeRcs, d.EtatDossier, e.Id FROM rcs.Identite AS e
            JOIN rcs.Identite AS i ON i.IdPersonne = e.IdPersonne JOIN rcs.Dossier AS d ON d.IdIdentite = i.Id
            WHERE e.Id IN ({string.Join(",", ids.Select((_, i) => $"@e{i}"))}) AND d.Genre = 'Rcs' ORDER BY d.NumeroGestion, d.Id;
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

    /// <summary>Le nombre de lignes de <c>v2.<paramref name="table"/></c> dont <paramref name="colonne"/> vise l'entreprise
    /// <paramref name="id"/>, sous n'importe lequel de ses noms ; zéro sans la table.</summary>
    internal static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne, int id, CancellationToken ct)
    {
        if (!await TableV2Async(cn, tx, table, ct)) return 0;
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM v2.[{table}] WHERE {PersonnesRcs.MemePersonne(colonne, "@id")};", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Le nombre de non-inscrits de l'entreprise <paramref name="id"/>, sous n'importe lequel de ses noms.</summary>
    internal static Task<int> CompterNonInscritsAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
        => CompterIdentitesAsync(cn, tx, "rcs.Dossier WHERE Genre = 'NonInscrit'", id, ct);

    /// <summary>Le nombre de <paramref name="lignes"/> (une table du modèle neuf et sa condition) qui visent l'une des identités de l'entreprise <paramref name="id"/>.</summary>
    private static async Task<int> CompterIdentitesAsync(SqlConnection cn, SqlTransaction? tx, string lignes, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM {lignes} AND {PersonnesRcs.MemePersonne("IdIdentite", "@id")};", cn, tx);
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
