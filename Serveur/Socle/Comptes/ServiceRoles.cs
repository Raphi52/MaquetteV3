using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Comptes;

/// <summary>Un rôle et tout ce qu'il relie : ses fonctions, les comptes qui l'ont.</summary>
internal sealed record RoleEntier(string Nom, string Libelle, bool ReserveAmitel, bool ReserveAdministrateur, string[] Fonctions, (int Id, string Compte)[] Comptes);

/// <summary>
/// CRÉER, MODIFIER, SUPPRIMER UN RÔLE (lot 26 du plan-30d57fd7, 01/01/2027) : ce que GESTROLE de RIG v2 fait et que la V3 n'avait pas. Donner ou retirer un rôle à un compte
/// reste à ServiceComptes.RoleAsync. Chaque geste s'écrit dans la transaction de l'appelant, avec son journal.
///
/// SOURCE : RIG v2 2026.6.6, Outils\Exe\Processus\PROC_ROLE\Edition\OPE_EDITION_ROLE.cs : « Ce nom de rôle existe déjà » (:129-131) ; le nom ne change plus après la création
/// (:232) ; un rôle réservé à Amitel ne se modifie pas hors d'Amitel (:216-237) ; les deux réserves ne se montrent qu'à qui peut les poser (:44-46) ; la suppression emporte ses
/// liens (HabilitationRoleUser.Delete). Processus\OPE_PROC_ROLE.cs:280-299 : les fonctions du rôle.
/// Une fonction de facturation ou d'encaissement donnée ou retirée à un rôle change les droits de tous ses comptes : évènement 130, comme un rôle donné (SOC-005 CA02).
/// </summary>
internal static class ServiceRoles
{
    internal const string MessageReserve = "Ce rôle n'est pas modifiable : il est commun à tous les greffes.";

    /// <summary>Le rôle <paramref name="nom"/> ; null s'il n'existe pas.</summary>
    internal static async Task<RoleEntier?> LireAsync(SqlConnection cn, SqlTransaction? tx, string nom, CancellationToken ct)
    {
        if ((await ServiceComptes.LireRolesAsync(cn, tx, ct)).FirstOrDefault(r => string.Equals(r.Nom, nom, StringComparison.OrdinalIgnoreCase)) is not { } role) return null;
        var fonctions = new List<string>();
        var comptes = new List<(int, string)>();
        await using var cmd = new SqlCommand("""
            SELECT Fonction FROM soc.RoleFonction WHERE Role = @role ORDER BY Fonction;
            SELECT c.Id, c.CompteWindows FROM soc.CompteRole AS r INNER JOIN soc.Compte AS c ON c.Id = r.IdCompte WHERE r.Role = @role ORDER BY c.CompteWindows;
            """, cn, tx);
        cmd.Parameters.Add(Texte("@role", role.Nom, 40));
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) fonctions.Add(l.GetString(0));
        await l.NextResultAsync(ct);
        while (await l.ReadAsync(ct)) comptes.Add((l.GetInt32(0), l.GetString(1)));
        return new RoleEntier(role.Nom, role.Libelle, role.ReserveAmitel, role.ReserveAdministrateur, [.. fonctions], [.. comptes]);
    }

    /// <summary>Crée le rôle <paramref name="voulu"/>, ou le met à cet état (<paramref name="avant"/> : celui lu dans la même transaction). Ses comptes ne sont pas regardés. L'appelant a contrôlé la saisie.</summary>
    internal static async Task EcrireAsync(SqlConnection cn, SqlTransaction tx, Appelant appelant, string ecran, RoleEntier? avant, RoleEntier voulu, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand(avant is null
            ? "INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur) VALUES (@role, @libelle, @amitel, @admin);"
            : "UPDATE soc.Role SET Libelle = @libelle, ReserveAmitel = @amitel, ReserveAdministrateur = @admin WHERE Nom = @role;", cn, tx))
        {
            cmd.Parameters.AddRange([Texte("@role", voulu.Nom, 40), Texte("@libelle", voulu.Libelle, 80),
                new("@amitel", SqlDbType.Bit) { Value = voulu.ReserveAmitel }, new("@admin", SqlDbType.Bit) { Value = voulu.ReserveAdministrateur }]);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var anciennes = avant?.Fonctions ?? [];
        var ajouts = voulu.Fonctions.Except(anciennes, StringComparer.OrdinalIgnoreCase).ToArray();
        var retraits = anciennes.Except(voulu.Fonctions, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var (fonction, ajouter) in ajouts.Select(f => (f, true)).Concat(retraits.Select(f => (f, false))))
        {
            await using var cmd = new SqlCommand(ajouter ? "INSERT INTO soc.RoleFonction (Role, Fonction) VALUES (@role, @f);" : "DELETE FROM soc.RoleFonction WHERE Role = @role AND Fonction = @f;", cn, tx);
            cmd.Parameters.AddRange([Texte("@role", voulu.Nom, 40), Texte("@f", fonction, 40)]);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await ComptabiliteAsync(cn, tx, appelant, voulu.Nom, ajouts, retraits, ct);
        await JournalGestes.EcrireAsync(cn, tx, appelant, ecran, "compte", $"le rôle {voulu.Nom}", voulu.Nom, avant is null ? "a cree" : "a modifie", avant is null ? null : Instantane(avant), Instantane(voulu), ct);
    }

    /// <summary>Supprime le rôle et ses liens ; chaque compte qui l'avait le perd, au journal des droits.</summary>
    internal static async Task SupprimerAsync(SqlConnection cn, SqlTransaction tx, Appelant appelant, string ecran, RoleEntier role, CancellationToken ct)
    {
        foreach (var (id, compte) in role.Comptes) await JournalGestes.EcrireDroitAsync(cn, tx, appelant, ecran, id, compte, role.Nom, ajout: false, ct);
        await ComptabiliteAsync(cn, tx, appelant, role.Nom, [], role.Fonctions, ct);
        await using (var cmd = new SqlCommand("DELETE FROM soc.CompteRole WHERE Role = @role; DELETE FROM soc.RoleFonction WHERE Role = @role; DELETE FROM soc.Role WHERE Nom = @role;", cn, tx))
        {
            cmd.Parameters.Add(Texte("@role", role.Nom, 40));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await JournalGestes.EcrireAsync(cn, tx, appelant, ecran, "compte", $"le rôle {role.Nom}", role.Nom, "a supprime", Instantane(role), null, ct);
    }

    private static async Task ComptabiliteAsync(SqlConnection cn, SqlTransaction tx, Appelant appelant, string role, string[] ajouts, string[] retraits, CancellationToken ct)
    {
        var comptables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT Code FROM soc.Fonction WHERE Comptabilite = 1 AND Code IN (SELECT value FROM STRING_SPLIT(@codes, ','));", cn, tx))
        {
            cmd.Parameters.Add(new SqlParameter("@codes", SqlDbType.NVarChar, -1) { Value = string.Join(',', ajouts.Concat(retraits)) });
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) comptables.Add(l.GetString(0));
        }
        if (comptables.Count == 0) return;
        string Liste(string verbe, string[] codes) => codes.Where(comptables.Contains).ToArray() is { Length: > 0 } c ? $"{verbe} : {string.Join(", ", c)}" : "";
        await JournalGestes.EcrireEvenementAsync(cn, tx, 130, "Habilitation d'utilisateur/Gestion des droits",
            $"Rôle {role} changé par {appelant.NomAffiche} ; fonctions de facturation ou d'encaissement {string.Join(" ; ", new[] { Liste("données", ajouts), Liste("retirées", retraits) }.Where(s => s.Length > 0))}", appelant, ct);
    }

    private static object Instantane(RoleEntier r) => new { r.Nom, r.Libelle, r.ReserveAmitel, r.ReserveAdministrateur, r.Fonctions };
    private static SqlParameter Texte(string nom, string valeur, int taille) => new(nom, SqlDbType.NVarChar, taille) { Value = valeur };
}
