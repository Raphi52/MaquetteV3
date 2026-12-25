using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;

// Les demandes de RIG_DEV dans une base jetable sans migrations : a plat, sous les noms de la V3 (la carte de l'import). rcs.DemandeLiee y est une table, rcs.Demande un autre nom d'elle.
internal static partial class Programme
{
    /// <summary>Les demandes que <paramref name="filtre"/> designe (colonnes DMND_*) et ce qu'elles concernent ; l'agent est retrouve par son numero de RIG v2 si la base a ses comptes.</summary>
    private static async Task RecopierDemandesAsync(SqlConnection v2, SqlConnection cn, string filtre)
    {
        var demande = ModeleNeuf.DeV2("DEMANDE")!;
        await RecopierAsync(v2, $"{demande.SourceV2.Replace("SELECT ", "SELECT DMND_ID_UTLST AS IdCompte, DMND_ID_AUTRE AS IdEntreprise, CONVERT(int, NULL) AS IdNonInscrit, ", StringComparison.Ordinal)} WHERE {filtre}", cn, "rcs.DemandeLiee");
        var objets = ReglesDemandes.CodesDesObjets.ToList();
        string Quand(Func<(string Code, string Nature, string Colonne), string> valeur) => string.Join(" ", objets.Select(o => $"WHEN '{o.Code}' THEN {valeur(o)}"));
        await RecopierAsync(v2, $"SELECT DSSDM_ID_DMND AS IdDemande, CASE RTRIM(DSSDM_CODE_SEQUENCEUR) {Quand(o => $"'{o.Nature}'")} END AS Nature, 'Principal' AS Role, "
                                + string.Join(", ", objets.Select(o => o.Colonne).Distinct().Select(c => $"CASE WHEN RTRIM(DSSDM_CODE_SEQUENCEUR) IN ({string.Join(", ", objets.Where(o => o.Colonne == c).Select(o => $"'{o.Code}'"))}) THEN TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) END AS {c}"))
                                + $" FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE {filtre})", cn, "rcs.DemandeObjet");
        await using var cmd = new SqlCommand("""
            CREATE SYNONYM rcs.Demande FOR rcs.DemandeLiee;
            IF OBJECT_ID('soc.Compte') IS NOT NULL EXEC ('UPDATE d SET IdCompte = c.Id FROM rcs.DemandeLiee AS d LEFT JOIN soc.Compte AS c ON c.IdV2 = d.IdCompte');
            """, cn);
        await cmd.ExecuteNonQueryAsync();
    }
}
