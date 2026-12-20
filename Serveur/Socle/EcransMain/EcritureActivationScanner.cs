using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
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
/// OÙ : dans la base V3 du greffe SEULE (v2.SCANNER, que l'écran lit : LectureScanners.cs), bornée à SCANR_ENABLED des lignes de ce
/// nom. La base V3 fait foi (lot 6 du plan-72560f4a, 19/12/2026 : la V3 vit sans la base V2 du greffe) ; tant que la base RIG v2 du
/// greffe existe, la RECOPIE y porte le changement (règle de SCANNER, Serveur/Recopie/ReglesParametresGreffe.cs), pour que la
/// numérisation de RIG v2 le voie -- et y fait remonter les scanners que la numérisation y insère. Jusqu'au 19/12/2026, l'écran
/// écrivait directement les deux bases et refusait sans la base V2.
/// </summary>
public static class EcritureActivationScanner
{
    /// <summary>Pourquoi un agent qui n'est pas d'Amitel ne peut pas activer un scanner (403, ModuleParametres).</summary>
    public const string MotifReserveAmitel = "Seul un agent d'Amitel active un scanner du greffe, comme dans « Gestion des scanners » de RIG v2.";

    public const string MotifInconnu = "Ce scanner n'est pas dans les scanners du greffe : rien n'est activé.";

    /// <summary>Active <paramref name="nom"/> dans v2.SCANNER de <paramref name="baseGreffe"/>, la base V3 du greffe.</summary>
    public static async Task<ScannerActive> ActiverAsync(SqlConnection baseGreffe, string nom, CancellationToken ct)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length == 0 || await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.SCANNER')", ct) is null) return new(false, MotifInconnu);

        await using var activer = new SqlCommand("UPDATE v2.SCANNER SET SCANR_ENABLED = 1 WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom;", baseGreffe);
        activer.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 200) { Value = nom });
        return await activer.ExecuteNonQueryAsync(ct) == 0 ? new(false, MotifInconnu) : new(true, null);
    }
}
