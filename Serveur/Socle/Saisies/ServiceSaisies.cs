using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Preferences;

namespace RigV3.Serveur.Socle.Saisies;

/// <summary>
/// Les saisies commencees d'un agent dans la base V3 de son greffe (SOC-030) : lire, poser, effacer. Le contenu est le JSON du
/// poste, jamais interprete. CE SONT DES DONNEES DE DOSSIERS : ni le contenu ni le contexte n'entrent dans un journal ou un message
/// d'erreur ; un refus nomme l'ecran et la borne, rien d'autre.
/// </summary>
public static class ServiceSaisies
{
    /// <summary>Les saisies du compte <paramref name="idCompte"/>, la plus recemment modifiee en dernier.</summary>
    public static async Task<List<SaisieGardee>> LireAsync(SqlConnection cn, int idCompte, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Ecran, Contexte, Contenu, CommenceeLe, ModifieeLe, ModifieeSur
            FROM soc.SaisieEnCours WHERE IdCompte = @id ORDER BY ModifieeLe, Ecran, Contexte;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idCompte });
        var saisies = new List<SaisieGardee>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            saisies.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetString(5)));
        return saisies;
    }

    /// <summary>Le motif du refus d'un envoi, ou null s'il peut s'ecrire.</summary>
    public static string? Refus(EnvoiSaisies? envoi)
    {
        if (RefusDuNombre(envoi?.Saisies) is { } nombre) return nombre;
        foreach (var s in envoi!.Saisies)
        {
            if (RefusDeLaCle(s?.Ecran, s?.Contexte) is { } cle) return cle;
            if (s!.Contenu is null) return $"La saisie de l'écran « {s.Ecran} » n'a pas de contenu.";
            if (s.Contenu.Length > BornesSaisies.TailleContenu)
                return $"La saisie de l'écran « {s.Ecran} » pèse {s.Contenu.Length} caractères : au-delà de {BornesSaisies.TailleContenu}, elle n'est pas gardée.";
        }
        return null;
    }

    /// <summary>Le motif du refus d'un effacement, ou null.</summary>
    public static string? Refus(EffacementSaisies? effacement)
        => RefusDuNombre(effacement?.Saisies) ?? effacement!.Saisies.Select(c => RefusDeLaCle(c?.Ecran, c?.Contexte)).FirstOrDefault(m => m is not null);

    private static string? RefusDuNombre<T>(IReadOnlyList<T>? saisies)
        => saisies is null ? "Aucune saisie envoyée."
            : saisies.Count > BornesSaisies.SaisiesParAgent ? $"{saisies.Count} saisies dans un envoi : {BornesSaisies.SaisiesParAgent} au plus."
            : null;

    private static string? RefusDeLaCle(string? ecran, string? contexte)
        => string.IsNullOrWhiteSpace(ecran) ? "Une saisie ne nomme pas son écran."
            : ecran.Length > BornesSaisies.LongueurEcran ? $"Code d'écran de {ecran.Length} caractères : {BornesSaisies.LongueurEcran} au plus."
            : contexte?.Length > BornesSaisies.LongueurContexte
                ? $"Le contexte de la saisie de l'écran « {ecran} » a {contexte.Length} caractères : {BornesSaisies.LongueurContexte} au plus."
            : null;

    /// <summary>
    /// Pose ou remplace les saisies envoyees, toutes ou aucune ; rend le nombre de saisies changees, ou le motif si l'agent en garderait
    /// plus de <see cref="BornesSaisies.SaisiesParAgent"/> (rien n'est alors ecrit). Une saisie identique n'est pas reecrite : sa
    /// date reste celle du dernier vrai changement.
    /// </summary>
    public static async Task<(int Changees, string? Refus)> PoserAsync(SqlConnection cn, int idCompte, EnvoiSaisies envoi, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await UnEnvoiALaFoisAsync(cn, tx, idCompte, ct);
        var changees = 0;
        foreach (var s in envoi.Saisies)
        {
            // Comparaison en binaire : le classement de la base confond « Clair » et « clair ».
            await using var cmd = new SqlCommand("""
                UPDATE soc.SaisieEnCours SET Contenu = @contenu, ModifieeLe = SYSDATETIME(), ModifieeSur = @serveur
                WHERE IdCompte = @id AND Ecran = @ecran AND Contexte = @contexte
                  AND CAST(Contenu AS varbinary(max)) <> CAST(@contenu AS varbinary(max));
                DECLARE @n int = @@ROWCOUNT;
                IF @n = 0 AND NOT EXISTS (SELECT 1 FROM soc.SaisieEnCours WHERE IdCompte = @id AND Ecran = @ecran AND Contexte = @contexte)
                BEGIN
                    INSERT INTO soc.SaisieEnCours (IdCompte, Ecran, Contexte, Contenu, ModifieeSur) VALUES (@id, @ecran, @contexte, @contenu, @serveur);
                    SET @n = 1;
                END
                SELECT @n;
                """, cn, tx);
            Cle(cmd, idCompte, s.Ecran, s.Contexte);
            cmd.Parameters.Add(new SqlParameter("@contenu", SqlDbType.NVarChar, -1) { Value = s.Contenu });
            cmd.Parameters.Add(new SqlParameter("@serveur", SqlDbType.NVarChar, 64) { Value = (object?)ServicePreferences.Borne(envoi.Serveur, 64) ?? DBNull.Value });
            changees += Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }
        await using (var compte = new SqlCommand("SELECT COUNT(*) FROM soc.SaisieEnCours WHERE IdCompte = @id;", cn, tx))
        {
            compte.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idCompte });
            if (Convert.ToInt32(await compte.ExecuteScalarAsync(ct)) > BornesSaisies.SaisiesParAgent)
                return (0, $"Vous avez déjà {BornesSaisies.SaisiesParAgent} saisies commencées : validez-en ou abandonnez-en une.");   // tx annulee en sortant
        }
        await tx.CommitAsync(ct);
        return (changees, null);
    }

    /// <summary>Efface les saisies nommees, et rend combien l'ont ete ; une saisie absente ne compte pas et n'est pas une erreur.</summary>
    public static async Task<int> EffacerAsync(SqlConnection cn, int idCompte, IReadOnlyList<CleSaisie> cles, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await UnEnvoiALaFoisAsync(cn, tx, idCompte, ct);
        var effacees = 0;
        foreach (var c in cles)
        {
            await using var cmd = new SqlCommand("DELETE FROM soc.SaisieEnCours WHERE IdCompte = @id AND Ecran = @ecran AND Contexte = @contexte;", cn, tx);
            Cle(cmd, idCompte, c.Ecran, c.Contexte);
            effacees += await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return effacees;
    }

    /// <summary>Les envois d'un MEME agent passent l'un apres l'autre, jusqu'a la fin de la transaction : ni doublon (dont le message
    /// de SQL Server citerait le contexte), ni interblocage, ni borne depassee a deux. Les autres agents n'attendent pas.</summary>
    private static async Task UnEnvoiALaFoisAsync(SqlConnection cn, SqlTransaction tx, int idCompte, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @r int;
            EXEC @r = sp_getapplock @Resource = @ressource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            SELECT @r;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@ressource", SqlDbType.NVarChar, 255) { Value = $"soc.SaisieEnCours:{idCompte}" });
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) < 0)
            throw new InvalidOperationException("Saisies commencees : un autre envoi du meme agent n'a pas fini en 15 secondes.");
    }

    private static void Cle(SqlCommand cmd, int idCompte, string ecran, string? contexte)
    {
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idCompte });
        cmd.Parameters.Add(new SqlParameter("@ecran", SqlDbType.NVarChar, BornesSaisies.LongueurEcran) { Value = ecran });
        cmd.Parameters.Add(new SqlParameter("@contexte", SqlDbType.NVarChar, BornesSaisies.LongueurContexte) { Value = contexte ?? "" });
    }
}
