using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES) : ACTIVER un scanner du greffe, pour que les agents puissent le choisir (demande du 10/12/2026 :
/// l'option B de l'écran -- chaque scanner montre ses étapes Réseau, Pilote, Déclaré, Activé, et le bouton de l'étape qui manque).
///
/// SOURCE (ancien RIG) : « Gestion des scanners » (Outils\Exe\OutilExploit\PROC_GESTION_SCANNER) coche « Actif » sur une ligne de
/// SCANNER (Etapes\OPE_SCANNER.cs:228-236 : SCANR_ENABLED = la case), table où la numérisation insère désactivé tout scanner qu'un
/// poste trouve (Classes\Scanner.cs, CreateScanner). L'outil se grise pour qui n'est pas d'Amitel (FORM_GESTION_SCANNER.cs:24-25,
/// « IsUserAmitel == false ») : la route est réservée de même (ModuleParametres).
///
/// OÙ : la table vit dans la base RIG v2 du greffe (que la numérisation de RIG v2 relit) ET dans sa copie de la base V3 (v2.SCANNER,
/// que l'écran lit : LectureScanners.cs). La recopie ne la porte pas d'une base à l'autre (aucune règle de recopie ne la nomme) :
/// l'écriture est DIRECTE dans les deux, dans UNE transaction de la connexion V3 (même instance, Q4, comme EcritureScannerDefaut),
/// bornée à SCANR_ENABLED des lignes de ce nom. Les deux ou rien : un scanner activé dans la V3 seule serait choisi par l'agent et
/// refusé par la numérisation de RIG v2.
/// </summary>
public static class EcritureActivationScanner
{
    /// <summary>Pourquoi un agent qui n'est pas d'Amitel ne peut pas activer un scanner (403, ModuleParametres).</summary>
    public const string MotifReserveAmitel = "Seul un agent d'Amitel active un scanner du greffe, comme dans « Gestion des scanners » de RIG v2.";

    public const string MotifInconnu = "Ce scanner n'est pas dans les scanners du greffe : rien n'est activé.";

    public static string MotifBaseAbsente(string baseV2)
        => $"La base RIG v2 du greffe ({baseV2}) est introuvable sur son serveur : rien n'est activé, la numérisation de RIG v2 le refuserait.";

    public const string MotifAbsentV2 = "Ce scanner n'est pas dans les scanners de RIG v2 pour ce greffe : rien n'est activé.";

    /// <summary>Active <paramref name="nom"/> dans v2.SCANNER de <paramref name="baseGreffe"/> et dans SCANNER de <paramref name="baseV2"/>.</summary>
    public static async Task<ScannerActive> ActiverAsync(SqlConnection baseGreffe, string baseV2, string nom, CancellationToken ct)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length == 0 || await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.SCANNER')", ct) is null) return new(false, MotifInconnu);
        if (await EcritureScannerDefaut.EtatBaseV2Async(baseGreffe, baseV2, ct) != 2) return new(false, MotifBaseAbsente(baseV2));

        await using var transaction = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using var activer = new SqlCommand($"""
            UPDATE v2.SCANNER SET SCANR_ENABLED = 1 WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom;
            DECLARE @v3 int = @@ROWCOUNT;
            UPDATE {Sql.Q(baseV2)}.dbo.SCANNER SET SCANR_ENABLED = 1 WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom;
            SELECT @v3 AS V3, @@ROWCOUNT AS V2;
            """, baseGreffe, transaction);
        activer.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 200) { Value = nom });
        int v3, v2;
        await using (var r = await activer.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            (v3, v2) = (r.GetInt32(0), r.GetInt32(1));
        }
        if (v3 == 0 || v2 == 0)
        {
            await transaction.RollbackAsync(ct);
            return new(false, v3 == 0 ? MotifInconnu : MotifAbsentV2);
        }
        await transaction.CommitAsync(ct);
        return new(true, null);
    }
}
