using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Entreprises;

/// <summary>
/// TRA-015 : LIRE une entreprise du greffe et ce qui la cite, dans la base V3 du greffe (lot 10 du plan « Reconstruction de RIG —
/// phase 3 » ; porte sur le modele des personnes au lot 39). Depuis RCS-004 (docs/reconstruction/modele-v3/personnes.md), l'entreprise de
/// RIG v2 (ENTREPRISE) est une PERSONNE (rcs.Personne) et ses noms dates (rcs.Identite, dont les numeros sont ceux de ENTREPRISE) :
///   - un dossier (rec.DossierRcs.IdEntreprise) vise une identite ; l'entreprise est la personne de cette identite, lue sous son identite
///     COURANTE (EstCourante = 1) : nom, civilite, sigle, forme juridique, code NAF ;
///   - son SIREN est celui de la personne (rcs.Personne.Siren, valide et attribue) ; a defaut, celui qu'elle a ecrit
///     (rcs.Identite.SirenDeclare : faux, ou porte par une autre personne -- les « SIREN a regarder » de l'import) ;
///   - ses dossiers, et ce qui la cite ailleurs (resté dans sa copie telle quelle : v2.PROCEDURE_COLLECTIVE, v2.PREVENTION, v2.PARTIE,
///     v2.DEBITEUR_END, v2.NON_INSCRIT...), se comptent PAR LA PERSONNE, toutes ses identites (PersonnesRcs.MemePersonne) : un acte vise le
///     nom de sa date. Une table v2.* absente de la base (greffe dont le transfert ne l'a pas copiée) compte pour zéro (<see cref="TableV2Async"/>).
/// L'IDENTIFIANT d'une entreprise (EntrepriseTrouvee.Id, FicheEntreprise.Id) est celui de son identite courante ; la fiche d'une identite
/// passee est celle de sa personne (un nom repris par un rapprochement, une fiche reunie par l'import).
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

    /// <summary>
    /// Les entreprises du greffe, une ligne par personne sous son identite courante (en tete du fichier) : Id (l'identite courante),
    /// IdPersonne, Civilite, Denomination (a defaut, le nom et le prenom), Patronyme, Prenom, NomUsage, Sigle, FormeJuridique, CodeNaf,
    /// Siren (celui de la personne, sinon celui qui est ecrit ; blancs retires, NULL si vide). La liste, la recherche et la fiche la lisent.
    /// </summary>
    internal const string Courantes = """
        SELECT c.Id, c.IdPersonne, ISNULL(c.Civilite, N'') AS Civilite,
               ISNULL(c.Denomination, LTRIM(RTRIM(CONCAT(c.Patronyme, N' ', c.Prenom)))) AS Denomination,
               c.Patronyme, c.Prenom, c.NomUsage, c.Sigle, c.FormeJuridique, c.CodeNaf,
               NULLIF(LTRIM(RTRIM(COALESCE(p.Siren, c.SirenDeclare))), N'') AS Siren
        FROM rcs.Identite AS c JOIN rcs.Personne AS p ON p.Id = c.IdPersonne
        WHERE c.EstCourante = 1
        """;

    /// <summary>« Un dossier de la personne de l'entreprise <paramref name="alias"/> » : la condition sur <c>d</c> (rec.DossierRcs) qu'une
    /// sous-requête pose.</summary>
    internal static string DossierDe(string alias, string d = "d")
        => $"{d}.IdEntreprise IN (SELECT pi.Id FROM rcs.Identite AS pi WHERE pi.IdPersonne = {alias}.IdPersonne)";

    /// <summary>Les entreprises dont la dénomination, le nom, le prénom, le sigle, le SIREN ou le numéro de gestion d'un dossier contient
    /// CHAQUE mot de <paramref name="texte"/> ; vide : aucune (on ne liste pas tout le registre).</summary>
    public static async Task<EntrepriseTrouvee[]> RechercherAsync(SqlConnection cn, string? texte, CancellationToken ct)
    {
        var mots = (texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToArray();
        if (mots.Length == 0) return [];
        var filtres = string.Join(" AND ", mots.Select((_, i) => $"""
            (e.Denomination LIKE @m{i} OR e.Patronyme LIKE @m{i} OR e.Prenom LIKE @m{i} OR e.Sigle LIKE @m{i} OR e.Siren LIKE @m{i}
             OR EXISTS (SELECT 1 FROM rec.DossierRcs AS d WHERE {DossierDe("e")} AND d.NumeroGestion LIKE @m{i}))
            """));
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) e.Id, e.Denomination, e.Civilite, e.Siren
            FROM ({Courantes}) AS e WHERE {filtres}
            ORDER BY e.Denomination, e.Id;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@plafond", SqlDbType.Int) { Value = Plafond });
        for (var i = 0; i < mots.Length; i++)
            cmd.Parameters.Add(new SqlParameter($"@m{i}", SqlDbType.NVarChar, 520) { Value = "%" + Echapper(mots[i]) + "%" });
        var lues = new List<(int Id, string Denomination, string Civilite, string? Siren)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                lues.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.IsDBNull(3) ? null : r.GetString(3)));
        var dossiers = await DossiersAsync(cn, null, [.. lues.Select(l => l.Id)], ct);
        return [.. lues.Select(l => new EntrepriseTrouvee(l.Id, l.Denomination, l.Civilite, l.Siren,
            dossiers.TryGetValue(l.Id, out var d) ? [.. d] : []))];
    }

    /// <summary>La fiche de l'entreprise de l'identite <paramref name="id"/> -- sa personne, sous son identite courante --, dans la
    /// transaction <paramref name="tx"/> s'il y en a une ; null si l'identite n'existe pas.</summary>
    public static async Task<FicheEntreprise?> FicheAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT e.Id, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.NomUsage, e.Sigle, e.Siren, e.FormeJuridique, e.CodeNaf
            FROM rcs.Identite AS v JOIN ({Courantes}) AS e ON e.IdPersonne = v.IdPersonne WHERE v.Id = @id;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        int courante;
        string civilite, denomination;
        string?[] autres;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            courante = r.GetInt32(0);
            civilite = r.GetString(1).Trim();
            denomination = r.GetString(2).Trim();
            autres = [.. Enumerable.Range(3, 7).Select(i => r.IsDBNull(i) ? null : r.GetString(i).Trim())];
        }
        var dossiers = (await DossiersAsync(cn, tx, [courante], ct)).TryGetValue(courante, out var d) ? d.ToArray() : [];
        var citations = new CitationsEntreprise(
            await CompterAsync(cn, tx, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_RPRTR", courante, ct),
            await CompterAsync(cn, tx, "v2.PREVENTION", "PREVE_ID_RPRTR", courante, ct),
            await CompterAsync(cn, tx, "v2.PARTIE", "PRT_ID_RPRTR", courante, ct),
            await CompterAsync(cn, tx, "v2.DEBITEUR_END", "DBEND_ID_RPRTR", courante, ct),
            await CompterAsync(cn, tx, "v2.NON_INSCRIT", "NINSC_ID_RPRTR", courante, ct));
        // ULT_G0DISS.cls : deux dossiers, deux non-inscrits, ou un dossier et un non-inscrit.
        var dissociable = dossiers.Length + citations.NonInscrits >= 2;
        return new FicheEntreprise(courante, civilite, denomination, autres[0], autres[1], autres[2], autres[3], autres[4], autres[5], autres[6],
            dossiers, citations, dissociable);
    }

    /// <summary>La personne de l'identite <paramref name="idIdentite"/> ; null si l'identite n'existe pas.</summary>
    internal static async Task<int?> PersonneAsync(SqlConnection cn, SqlTransaction? tx, int idIdentite, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT IdPersonne FROM rcs.Identite WHERE Id = @id;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idIdentite });
        return await cmd.ExecuteScalarAsync(ct) as int?;
    }

    /// <summary>Le dossier <paramref name="idDossier"/> et l'identite qu'il vise ; null s'il n'existe pas.</summary>
    internal static async Task<(DossierDeLEntreprise Dossier, int? IdEntreprise)?> DossierAsync(SqlConnection cn, SqlTransaction? tx, int idDossier,
                                                                                               CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Id, NumeroGestion, TypeRcs, EtatDossier, IdEntreprise FROM rec.DossierRcs WHERE Id = @id;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idDossier });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (Dossier(r), r.IsDBNull(4) ? null : r.GetInt32(4));
    }

    /// <summary>Les dossiers de chaque entreprise de <paramref name="courantes"/> (identites courantes), quelle que soit l'identite de sa
    /// personne qu'ils visent, par numéro de gestion.</summary>
    internal static async Task<Dictionary<int, List<DossierDeLEntreprise>>> DossiersAsync(SqlConnection cn, SqlTransaction? tx, int[] courantes,
                                                                                          CancellationToken ct)
    {
        var parEntreprise = new Dictionary<int, List<DossierDeLEntreprise>>();
        if (courantes.Length == 0) return parEntreprise;
        await using var cmd = new SqlCommand($"""
            SELECT d.Id, d.NumeroGestion, d.TypeRcs, d.EtatDossier, c.Id
            FROM rec.DossierRcs AS d
            JOIN rcs.Identite AS v ON v.Id = d.IdEntreprise
            JOIN rcs.Identite AS c ON c.IdPersonne = v.IdPersonne AND c.EstCourante = 1
            WHERE c.Id IN ({string.Join(",", courantes.Select((_, i) => $"@e{i}"))}) ORDER BY d.NumeroGestion, d.Id;
            """, cn, tx);
        for (var i = 0; i < courantes.Length; i++) cmd.Parameters.Add(new SqlParameter($"@e{i}", SqlDbType.Int) { Value = courantes[i] });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var e = r.GetInt32(4);
            if (!parEntreprise.TryGetValue(e, out var liste)) parEntreprise[e] = liste = [];
            liste.Add(Dossier(r));
        }
        return parEntreprise;
    }

    /// <summary>La table <paramref name="table"/> de RIG v2, nommee avec son schema par l'appelant (« v2.PARTIE » : le banc LecturesV2Check
    /// range la lecture dans le domaine de sa table), existe-t-elle dans la base du greffe ?</summary>
    internal static async Task<bool> TableV2Async(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t, N'U');", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 300) { Value = table });
        return await cmd.ExecuteScalarAsync(ct) is int;
    }

    /// <summary>Le nombre de lignes de <paramref name="table"/> (nommee avec son schema, « v2.PARTIE ») dont <paramref name="colonne"/> vise
    /// une identite de la personne de <paramref name="id"/> (PersonnesRcs.MemePersonne) ; zéro sans la table.</summary>
    internal static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne, int id, CancellationToken ct)
    {
        if (!await TableV2Async(cn, tx, table, ct)) return 0;
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM {table} WHERE {PersonnesRcs.MemePersonne($"[{colonne}]", "@id")};", cn, tx);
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
