using System.Data;
using Microsoft.Data.SqlClient;

namespace RigV3.Livraison;

/// <summary>
/// LES COMPTES D'AMITEL DANS LA BASE COMMUNE (lot 12 du plan-30d57fd7, 26/12/2026). La supervision, le certificat et les defauts signales se lisent avec un compte marque
/// Amitel de la base COMMUNE ; une base commune neuve n'en a aucun, et aucun ecran ne peut y creer le premier. On les reprend de la base V3 d'un greffe deja passe, ou la marque
/// Amitel vient de RIG v2 : jamais d'un nom saisi ici.
/// </summary>
public static class ComptesAmitel
{
    /// <summary>Copie les comptes marques Amitel et actifs (ou les seuls nommes), leurs roles ; un compte deja la est laisse tel quel. Rend les comptes copies.</summary>
    public static async Task<IReadOnlyList<string>> ReprendreAsync(string commune, string greffeV3, IReadOnlyCollection<string>? seuls, CancellationToken ct = default)
    {
        await using var source = new SqlConnection(greffeV3);
        await using var cible = new SqlConnection(commune);
        await source.OpenAsync(ct);
        await cible.OpenAsync(ct);
        var comptes = await LireAsync(source, "SELECT * FROM soc.Compte WHERE EstAmitel = 1 AND Desactive = 0 ORDER BY CompteWindows;", ct);
        if (seuls is not null)
        {
            var inconnus = seuls.Where(n => !comptes.AsEnumerable().Any(c => Nom(c).Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            if (inconnus.Count > 0) throw new ArgumentException($"{string.Join(", ", inconnus)} : pas un compte actif marque Amitel de {source.Database}.");
        }
        var roles = await LireAsync(source, "SELECT cr.IdCompte, r.Nom, r.Libelle, r.ReserveAmitel, r.ReserveAdministrateur FROM soc.CompteRole cr JOIN soc.Role r ON r.Nom = cr.Role;", ct);
        var copies = new List<string>();
        await using var tx = (SqlTransaction)await cible.BeginTransactionAsync(ct);
        foreach (var c in comptes.AsEnumerable().Where(c => seuls is null || seuls.Contains(Nom(c), StringComparer.OrdinalIgnoreCase)))
        {
            await using var creer = new SqlCommand("""
                IF EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = @compte) SELECT 0;
                ELSE
                BEGIN
                    DECLARE @service int = (SELECT TOP (1) Id FROM soc.Service WHERE CodeGreffe = '9999' AND Abrege = 'AMITEL');
                    IF @service IS NULL BEGIN INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('9999', 'AMITEL', 'Amitel'); SET @service = SCOPE_IDENTITY(); END;
                    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur, EstAssistance)
                    VALUES (@compte, @nom, @prenom, @abrege, @civilite, '9999', @service, 0, 1, @admin, @assistance);
                    SELECT CONVERT(int, SCOPE_IDENTITY());
                END
                """, cible, tx);
            foreach (var (p, colonne) in new[] { ("@compte", "CompteWindows"), ("@nom", "Nom"), ("@prenom", "Prenom"), ("@abrege", "Abrege"), ("@civilite", "Civilite"), ("@admin", "EstAdministrateur"), ("@assistance", "EstAssistance") })
                creer.Parameters.AddWithValue(p, c[colonne]);
            if (Convert.ToInt32(await creer.ExecuteScalarAsync(ct)) is not (> 0 and var id)) continue;
            copies.Add(Nom(c));
            foreach (var r in roles.AsEnumerable().Where(r => r["IdCompte"].Equals(c["Id"])))
            {
                await using var role = new SqlCommand("""
                    IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = @nom) INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur) VALUES (@nom, @libelle, @amitel, @admin);
                    INSERT INTO soc.CompteRole (IdCompte, Role) VALUES (@id, @nom);
                    """, cible, tx);
                foreach (var (p, colonne) in new[] { ("@nom", "Nom"), ("@libelle", "Libelle"), ("@amitel", "ReserveAmitel"), ("@admin", "ReserveAdministrateur") }) role.Parameters.AddWithValue(p, r[colonne]);
                role.Parameters.AddWithValue("@id", id);
                await role.ExecuteNonQueryAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        return copies;
    }

    private static string Nom(DataRow compte) => (string)compte["CompteWindows"];

    private static async Task<DataTable> LireAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var t = new DataTable();
        t.Load(r);
        return t;
    }
}
